use alloc::{collections::TryReserveError, vec::Vec};

use super::{
	Admission, AdmissionError, Delivery, EventKey, Handler, JobId, PayloadAccess, Rejected,
	job_reservation::JobReservation, pending_event::PendingEvent,
};

/// Bounded, single-dispatcher queue. Capacity counts handler calls, including job reservations.
pub struct Scheduler<T> {
	events: Vec<PendingEvent<T>>,
	jobs: Vec<JobReservation>,
	capacity: usize,
	job_capacity: usize,
	pending: usize,
	reserved: usize,
	next_id: u64,
	dispatching: bool,
}

impl<T> Scheduler<T> {
	pub fn new(capacity: usize, job_capacity: usize) -> Result<Self, TryReserveError> {
		let mut events = Vec::new();
		events.try_reserve_exact(capacity)?;
		let mut jobs = Vec::new();
		jobs.try_reserve_exact(job_capacity)?;

		Ok(Self {
			events,
			jobs,
			capacity,
			job_capacity,
			pending: 0,
			reserved: 0,
			next_id: 0,
			dispatching: false,
		})
	}

	pub fn pending(&self) -> usize {
		self.pending
	}

	pub fn reserved(&self) -> usize {
		self.reserved
	}

	pub fn available(&self) -> usize {
		self.capacity - self.pending - self.reserved
	}

	pub fn emit(
		&mut self,
		source: EventKey,
		payload: T,
		handlers: Vec<Handler>,
		coalescing: bool,
	) -> Result<Admission, Rejected<T>> {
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
					&& event.handlers == handlers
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

		Ok(self.enqueue(source, payload, handlers, coalescing))
	}

	/// Reserve all completion slots before a blocking job can be accepted by the worker.
	pub fn reserve_job(
		&mut self,
		owner: u64,
		handlers: Vec<Handler>,
	) -> Result<JobId, AdmissionError> {
		Self::validate_handlers(&handlers)?;

		if self.jobs.len() >= self.job_capacity {
			return Err(AdmissionError::JobQueueFull);
		}

		if handlers.len() > self.available() {
			return Err(AdmissionError::QueueFull);
		}

		let id = JobId(self.allocate_id());
		self.reserved += handlers.len();
		self.jobs.push(JobReservation {
			id,
			owner,
			handlers,
		});

		Ok(id)
	}

	pub fn complete_job(&mut self, id: JobId, payload: T) -> Result<Admission, Rejected<T>> {
		let Some(index) = self.jobs.iter().position(|job| job.id == id) else {
			return Err(Rejected {
				reason: AdmissionError::InvalidReservation,
				payload,
			});
		};

		let job = self.jobs.remove(index);
		self.reserved -= job.handlers.len();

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

		self.reserved -= self.jobs.remove(index).handlers.len();

		true
	}

	/// The callback may submit additional work, but cannot dispatch another handler recursively.
	pub fn dispatch_next<R>(
		&mut self,
		handle: impl FnOnce(&mut Self, Handler, Delivery<'_, T>) -> R,
	) -> Option<R> {
		if self.dispatching {
			return None;
		}

		let (event_index, handler_index) = self.next_handler()?;
		let event = &mut self.events[event_index];
		let id = event.id;
		let mut payload = event.payload.take().expect("pending event payload");
		event.started = true;
		let handler = event.handlers.remove(handler_index);
		self.pending -= 1;

		if event.handlers.is_empty() {
			self.events.remove(event_index);
		}

		self.dispatching = true;
		let result = match handler.access {
			PayloadAccess::Read => handle(self, handler, Delivery::Read(&payload)),
			PayloadAccess::Mutable => handle(self, handler, Delivery::Mutable(&mut payload)),
			PayloadAccess::Move => {
				let result = handle(self, handler, Delivery::Move(payload));
				self.dispatching = false;

				return Some(result);
			},
		};
		self.dispatching = false;

		if let Some(event) = self.events.iter_mut().find(|event| event.id == id) {
			event.payload = Some(payload);
		}

		Some(result)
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
				return false;
			}

			job.handlers
				.retain(|handler| handler.component != component);

			true
		});
		self.pending = self.events.iter().map(|event| event.handlers.len()).sum();
		self.reserved = self.jobs.iter().map(|job| job.handlers.len()).sum();
	}

	pub fn clear(&mut self) {
		self.events.clear();
		self.jobs.clear();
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

	fn validate_handlers(handlers: &[Handler]) -> Result<(), AdmissionError> {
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
