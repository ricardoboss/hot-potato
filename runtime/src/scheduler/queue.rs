use alloc::{borrow::Cow, collections::TryReserveError, vec::Vec};

use super::{
	Admission, AdmissionError, Delivery, EventKey, Handler, JobId, PayloadAccess, Rejected,
	TimerId, job_reservation::JobReservation, pending_event::PendingEvent,
	timer_reservation::TimerReservation,
};

/// Bounded, single-dispatcher queue. Capacity counts handler calls, including job reservations.
pub struct Scheduler<T, J = ()> {
	events: Vec<PendingEvent<T>>,
	jobs: Vec<JobReservation<J>>,
	timers: Vec<TimerReservation>,
	capacity: usize,
	job_capacity: usize,
	pending: usize,
	reserved: usize,
	generation: u32,
	next_id: u64,
	dispatching: bool,
}

impl<T> Scheduler<T> {
	pub fn new(capacity: usize, job_capacity: usize) -> Result<Self, TryReserveError> {
		Self::with_job_payloads(capacity, job_capacity)
	}

	pub fn reserve_job(
		&mut self,
		owner: u64,
		handlers: Vec<Handler>,
	) -> Result<JobId, AdmissionError> {
		self.reserve_ranked_job(owner, 0, handlers)
	}

	pub fn reserve_ranked_job(
		&mut self,
		owner: u64,
		rank: i32,
		handlers: Vec<Handler>,
	) -> Result<JobId, AdmissionError> {
		self.submit_job(owner, rank, (), handlers)
			.map_err(|rejected| rejected.reason)
	}

	pub fn start_next_job(&mut self) -> Option<JobId> {
		self.take_next_job().map(|(id, ())| id)
	}
}

impl<T, J> Scheduler<T, J> {
	pub fn with_job_payloads(
		capacity: usize,
		job_capacity: usize,
	) -> Result<Self, TryReserveError> {
		let mut events = Vec::new();
		events.try_reserve_exact(capacity)?;
		let mut jobs = Vec::new();
		jobs.try_reserve_exact(job_capacity)?;

		Ok(Self {
			events,
			jobs,
			timers: Vec::new(),
			capacity,
			job_capacity,
			pending: 0,
			reserved: 0,
			generation: super::generation::next_generation(),
			next_id: 0,
			dispatching: false,
		})
	}

	pub fn has_running_job(&self) -> bool {
		self.jobs.iter().any(|job| job.running)
	}

	pub fn pending(&self) -> usize {
		self.pending
	}

	pub fn reserved(&self) -> usize {
		self.reserved
	}

	pub(super) fn capacity(&self) -> usize {
		self.capacity
	}

	pub fn available(&self) -> usize {
		self.capacity - self.pending - self.reserved
	}

	pub fn emit<'a>(
		&mut self,
		source: EventKey,
		payload: T,
		handlers: impl Into<Cow<'a, [Handler]>>,
		coalescing: bool,
	) -> Result<Admission, Rejected<T>> {
		let handlers = handlers.into();
		if let Err(reason) = Self::validate_handlers(&handlers) {
			return Err(Rejected { reason, payload });
		}

		if handlers.is_empty() {
			return Ok(Admission::NoSubscribers);
		}

		if coalescing
			&& let Some(event) = self.events.iter_mut().find(|event| {
				event.coalescing
					&& !event.started
					&& event.source == source
					&& event.handlers == handlers.as_ref()
			}) {
			event.payload = Some(payload);

			return Ok(Admission::Coalesced);
		}

		if handlers.len() > self.available() {
			return Err(Rejected {
				reason: AdmissionError::QueueFull,
				payload,
			});
		}

		let handlers = match handlers {
			Cow::Owned(handlers) => handlers,
			Cow::Borrowed(subscriptions) => {
				let mut handlers = Vec::new();
				if handlers.try_reserve_exact(subscriptions.len()).is_err() {
					return Err(Rejected {
						reason: AdmissionError::OutOfMemory,
						payload,
					});
				}

				handlers.extend_from_slice(subscriptions);
				handlers
			},
		};
		Ok(self.enqueue(source, payload, handlers, coalescing))
	}

	/// Admit owned work and reserve every completion slot atomically.
	pub fn submit_job(
		&mut self,
		owner: u64,
		rank: i32,
		task: J,
		handlers: Vec<Handler>,
	) -> Result<JobId, Rejected<J>> {
		self.submit_job_at(owner, rank, task, handlers, None)
	}

	/// Reserve delayed work using the same bounded admission as immediate jobs.
	pub fn submit_job_at(
		&mut self,
		owner: u64,
		rank: i32,
		task: J,
		handlers: Vec<Handler>,
		utc_deadline: Option<u64>,
	) -> Result<JobId, Rejected<J>> {
		if let Err(reason) = Self::validate_handlers(&handlers) {
			return Err(Rejected {
				reason,
				payload: task,
			});
		}
		if self.jobs.len() >= self.job_capacity {
			return Err(Rejected {
				reason: AdmissionError::JobQueueFull,
				payload: task,
			});
		}
		if handlers.len() > self.available() {
			return Err(Rejected {
				reason: AdmissionError::QueueFull,
				payload: task,
			});
		}
		let id = JobId(self.generation, self.allocate_id());
		self.reserved += handlers.len();
		self.jobs.push(JobReservation {
			id,
			owner,
			rank,
			utc_deadline,
			running: false,
			canceled: false,
			handlers,
			task: Some(task),
		});

		Ok(id)
	}

	/// Transfer exactly one admitted job to the worker in rank/FIFO order.
	pub fn take_next_job(&mut self) -> Option<(JobId, J)> {
		self.take_next_job_at(None)
	}

	pub fn take_next_job_at(&mut self, utc: Option<u64>) -> Option<(JobId, J)> {
		if self.has_running_job() {
			return None;
		}
		let job = self
			.jobs
			.iter_mut()
			.filter(|job| {
				job.utc_deadline
					.is_none_or(|deadline| utc.is_some_and(|now| now >= deadline))
			})
			.min_by_key(|job| job.rank)?;
		job.running = true;
		Some((job.id, job.task.take().expect("admitted job payload")))
	}

	pub fn next_job_delay(&self, utc: Option<u64>) -> Option<u64> {
		if self.has_running_job() {
			return None;
		}
		self.jobs
			.iter()
			.filter_map(|job| match job.utc_deadline {
				None => Some(0),
				Some(deadline) => utc.map(|now| deadline.saturating_sub(now)),
			})
			.min()
	}

	pub fn complete_job(&mut self, id: JobId, payload: T) -> Result<Admission, Rejected<T>> {
		let Some(index) = self.jobs.iter().position(|job| job.id == id && job.running) else {
			return Err(Rejected {
				reason: AdmissionError::InvalidReservation,
				payload,
			});
		};

		let job = self.jobs.remove(index);
		self.reserved -= job.handlers.len();
		if job.canceled {
			return Err(Rejected {
				reason: AdmissionError::InvalidReservation,
				payload,
			});
		}

		Ok(self.enqueue(
			EventKey {
				component: job.owner,
				event: 0,
			},
			payload,
			job.handlers,
			false,
		))
	}

	pub fn cancel_job(&mut self, id: JobId) -> bool {
		let Some(index) = self.jobs.iter().position(|job| job.id == id) else {
			return false;
		};

		let job = &mut self.jobs[index];
		if job.canceled {
			return false;
		}

		self.reserved -= job.handlers.len();
		if job.running {
			job.handlers.clear();
			job.canceled = true;
		} else {
			self.jobs.remove(index);
		}

		true
	}

	pub(super) fn reserve_timer(
		&mut self,
		id: TimerId,
		source: EventKey,
		handlers: Vec<Handler>,
	) -> Result<(), AdmissionError> {
		Self::validate_handlers(&handlers)?;
		if handlers.len() > self.available() {
			return Err(AdmissionError::QueueFull);
		}
		self.timers
			.try_reserve(1)
			.map_err(|_| AdmissionError::OutOfMemory)?;
		self.reserved += handlers.len();
		self.timers.push(TimerReservation {
			id,
			source,
			handlers,
		});
		Ok(())
	}

	pub(super) fn complete_timer(
		&mut self,
		id: TimerId,
		payload: T,
	) -> Result<Admission, Rejected<T>> {
		let Some(index) = self.timers.iter().position(|timer| timer.id == id) else {
			return Err(Rejected {
				reason: AdmissionError::InvalidReservation,
				payload,
			});
		};
		let timer = self.timers.remove(index);
		self.reserved -= timer.handlers.len();
		Ok(self.enqueue(timer.source, payload, timer.handlers, false))
	}

	pub(super) fn cancel_timer(&mut self, id: TimerId) {
		if let Some(index) = self.timers.iter().position(|timer| timer.id == id) {
			self.reserved -= self.timers.remove(index).handlers.len();
		}
	}

	/// The callback may submit additional work, but cannot dispatch another handler recursively.
	pub fn dispatch_next<R>(
		&mut self,
		handle: impl FnOnce(&mut Self, Handler, Delivery<'_, T>) -> R,
	) -> Option<R> {
		self.dispatch_next_payload(|scheduler, handler, payload| {
			handle(
				scheduler,
				handler,
				Delivery::from_payload(payload, handler.access),
			)
		})
	}

	pub(crate) fn dispatch_next_payload<R>(
		&mut self,
		handle: impl FnOnce(&mut Self, Handler, &mut Option<T>) -> R,
	) -> Option<R> {
		if self.dispatching {
			return None;
		}

		let (event_index, handler_index) = self.next_handler()?;
		let event = &mut self.events[event_index];
		let id = event.id;
		let mut payload = event.payload.take();
		event.started = true;
		let handler = event.handlers.remove(handler_index);
		self.pending -= 1;

		if event.handlers.is_empty() {
			self.events.remove(event_index);
		}

		self.dispatching = true;
		let result = handle(self, handler, &mut payload);
		self.dispatching = false;

		if let Some(event) = self.events.iter_mut().find(|event| event.id == id) {
			event.payload = payload;
		}

		Some(result)
	}

	/// Retain only admitted deliveries whose exact connection is still present.
	pub(super) fn retain_event_handlers(&mut self, source: EventKey, handlers: &[Handler]) {
		self.events.retain_mut(|event| {
			if event.source != source {
				return true;
			}

			event.handlers.retain(|handler| handlers.contains(handler));
			!event.handlers.is_empty()
		});
		self.recount();
	}

	/// Component identities represent live instances, not reusable type names.
	pub fn invalidate_component(&mut self, component: u64) {
		self.events.retain_mut(|event| {
			if event.source.component == component {
				return false;
			}

			event
				.handlers
				.retain(|handler| handler.component != component);

			!event.handlers.is_empty()
		});
		self.jobs.retain_mut(|job| {
			if job.owner == component {
				job.handlers.clear();
				job.canceled = true;
				return job.running;
			}

			job.handlers
				.retain(|handler| handler.component != component);

			true
		});
		self.timers.retain_mut(|timer| {
			if timer.source.component == component {
				return false;
			}
			timer
				.handlers
				.retain(|handler| handler.component != component);
			true
		});
		self.recount();
	}

	/// Rebind retained callbacks before activating a replacement image.
	/// Missing mappings invalidate obsolete callbacks and release their slots.
	pub(super) fn remap_handlers(
		&mut self,
		pending: &mut impl FnMut(Handler) -> Option<usize>,
		subscription: &mut impl FnMut(Handler) -> Option<usize>,
		mut retain_job: impl FnMut(u64) -> bool,
	) {
		self.events.retain_mut(|event| {
			super::remap_handlers::remap(&mut event.handlers, pending);
			!event.handlers.is_empty()
		});
		self.jobs.retain_mut(|job| {
			super::remap_handlers::remap(&mut job.handlers, pending);
			if !retain_job(job.owner) {
				job.handlers.clear();
				job.canceled = true;
				return job.running;
			}
			true
		});
		for timer in &mut self.timers {
			super::remap_handlers::remap(&mut timer.handlers, subscription);
		}
		self.recount();
	}

	fn recount(&mut self) {
		self.pending = self.events.iter().map(|event| event.handlers.len()).sum();
		self.reserved = self
			.jobs
			.iter()
			.map(|job| job.handlers.len())
			.sum::<usize>()
			+ self
				.timers
				.iter()
				.map(|timer| timer.handlers.len())
				.sum::<usize>();
	}

	pub fn clear(&mut self) {
		self.events.clear();
		self.jobs.retain_mut(|job| {
			job.handlers.clear();
			job.canceled = true;
			job.running
		});
		self.timers.clear();
		self.pending = 0;
		self.reserved = 0;
	}

	fn enqueue(
		&mut self,
		source: EventKey,
		payload: T,
		handlers: Vec<Handler>,
		coalescing: bool,
	) -> Admission {
		if handlers.is_empty() {
			return Admission::NoSubscribers;
		}

		let id = self.allocate_id();
		self.pending += handlers.len();
		self.events.push(PendingEvent {
			id,
			source,
			payload: Some(payload),
			handlers,
			coalescing,
			started: false,
		});

		Admission::Queued
	}

	pub(super) fn validate_handlers(handlers: &[Handler]) -> Result<(), AdmissionError> {
		if handlers
			.iter()
			.filter(|handler| handler.access == PayloadAccess::Move)
			.count() > 1
		{
			return Err(AdmissionError::MultipleConsumers);
		}

		Ok(())
	}

	fn allocate_id(&mut self) -> u64 {
		let id = self.next_id;
		self.next_id += 1;

		id
	}

	fn next_handler(&self) -> Option<(usize, usize)> {
		let mut best = None;

		for (event_index, event) in self.events.iter().enumerate() {
			for (handler_index, handler) in event.handlers.iter().enumerate() {
				if handler.access == PayloadAccess::Move && event.handlers.len() > 1 {
					continue;
				}

				if best.is_none_or(|(rank, _, _)| handler.rank < rank) {
					best = Some((handler.rank, event_index, handler_index));
				}
			}
		}

		best.map(|(_, event, handler)| (event, handler))
	}
}
