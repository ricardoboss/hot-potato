use alloc::{collections::TryReserveError, vec::Vec};

use super::{
	Admission, AdmissionError, Handler, Rejected, Scheduler, TimerError, TimerExpiration, TimerId,
	TimerSpec, TimerTick, timer::Timer, timer_resource::TimerResource,
};

/// Runtime-owned monotonic deadlines; accepted one-shots reserve all subscribers.
pub struct TimerQueue {
	timers: Vec<Timer>,
	resources: Vec<TimerResource>,
	capacity: usize,
	generation: u32,
	next_id: u64,
}

impl TimerQueue {
	pub fn new(capacity: usize) -> Result<Self, TryReserveError> {
		let mut timers = Vec::new();
		timers.try_reserve_exact(capacity)?;

		Ok(Self {
			timers,
			resources: Vec::new(),
			capacity,
			generation: super::generation::next_generation(),
			next_id: 0,
		})
	}

	pub fn schedule<T, J>(
		&mut self,
		scheduler: &mut Scheduler<T, J>,
		spec: TimerSpec,
	) -> Result<TimerId, AdmissionError> {
		if self.occupied() >= self.capacity {
			return Err(AdmissionError::TimerQueueFull);
		}

		self.schedule_inner(scheduler, spec)
	}

	fn occupied(&self) -> usize {
		self.resources.len()
			+ self
				.timers
				.iter()
				.filter(|timer| {
					!self
						.resources
						.iter()
						.any(|resource| resource.active == Some(timer.id))
				})
				.count()
	}

	fn schedule_inner<T, J>(
		&mut self,
		scheduler: &mut Scheduler<T, J>,
		mut spec: TimerSpec,
	) -> Result<TimerId, AdmissionError> {
		if self.timers.len() >= self.capacity {
			return Err(AdmissionError::TimerQueueFull);
		}

		Scheduler::<T>::validate_handlers(&spec.handlers)?;
		let id = TimerId(self.generation, self.next_id);
		if spec.period.is_none() {
			scheduler.reserve_timer(id, spec.source, core::mem::take(&mut spec.handlers))?;
		}
		self.next_id += 1;
		self.timers.push(Timer { id, spec });

		Ok(id)
	}

	pub(crate) fn create_resource(
		&mut self,
		owner: u64,
		coalescing: bool,
	) -> Result<u64, TimerError> {
		if self.occupied() >= self.capacity {
			return Err(TimerError::TimerLimit);
		}

		let id = u32::try_from(self.next_id)
			.ok()
			.and_then(|id| id.checked_add(1))
			.ok_or(TimerError::TimerLimit)?;
		let handle = (u64::from(self.generation) << 32) | u64::from(id);
		self.resources
			.try_reserve(1)
			.map_err(|_| AdmissionError::OutOfMemory)?;
		self.next_id += 1;
		self.resources.push(TimerResource {
			handle,
			owner,
			handlers: Vec::new(),
			coalescing,
			active: None,
		});
		Ok(handle)
	}

	fn resource_index(&self, owner: u64, handle: u64) -> Result<usize, TimerError> {
		self.resources
			.iter()
			.position(|resource| resource.handle == handle && resource.owner == owner)
			.ok_or(TimerError::InvalidHandle)
	}

	fn is_armed(&self, index: usize) -> bool {
		self.resources[index]
			.active
			.is_some_and(|id| self.timers.iter().any(|timer| timer.id == id))
	}

	pub(crate) fn subscribe_resource<T, J>(
		&mut self,
		scheduler: &Scheduler<T, J>,
		owner: u64,
		handle: u64,
		function: usize,
		rank: i32,
	) -> Result<(), TimerError> {
		let index = self.resource_index(owner, handle)?;
		if self.is_armed(index) {
			return Err(TimerError::Armed);
		}

		if self
			.resources
			.iter()
			.map(|resource| resource.handlers.len())
			.sum::<usize>()
			>= scheduler.capacity()
		{
			return Err(TimerError::SubscriptionLimit);
		}

		let handlers = &mut self.resources[index].handlers;
		if handlers.iter().any(|handler| handler.function == function) {
			return Err(TimerError::DuplicateSubscription);
		}

		handlers
			.try_reserve(1)
			.map_err(|_| TimerError::OutOfMemory)?;
		handlers.push(Handler {
			component: owner,
			function,
			rank,
			access: super::PayloadAccess::Read,
		});
		Ok(())
	}

	pub(crate) fn unsubscribe_resource(
		&mut self,
		owner: u64,
		handle: u64,
		function: usize,
	) -> Result<(), TimerError> {
		let index = self.resource_index(owner, handle)?;
		if self.is_armed(index) {
			return Err(TimerError::Armed);
		}

		let handlers = &mut self.resources[index].handlers;
		let index = handlers
			.iter()
			.position(|handler| handler.function == function)
			.ok_or(TimerError::MissingSubscription)?;
		handlers.remove(index);
		Ok(())
	}

	pub(crate) fn arm_resource<T, J>(
		&mut self,
		scheduler: &mut Scheduler<T, J>,
		owner: u64,
		handle: u64,
		deadline: u64,
		period: Option<core::num::NonZeroU64>,
	) -> Result<(), TimerError> {
		let index = self.resource_index(owner, handle)?;
		if self.is_armed(index) {
			return Err(TimerError::Armed);
		}
		let resource = &self.resources[index];
		let mut handlers = Vec::new();
		handlers
			.try_reserve_exact(resource.handlers.len())
			.map_err(|_| AdmissionError::OutOfMemory)?;
		handlers.extend_from_slice(&resource.handlers);
		let spec = TimerSpec {
			source: super::EventKey {
				component: owner,
				event: handle as u32,
			},
			deadline,
			period,
			handlers,
			coalescing: resource.coalescing,
		};
		let id = self.schedule_inner(scheduler, spec)?;
		self.resources[index].active = Some(id);
		Ok(())
	}

	pub(crate) fn cancel_resource<T, J>(
		&mut self,
		scheduler: &mut Scheduler<T, J>,
		owner: u64,
		handle: u64,
	) -> Result<(), TimerError> {
		let index = self.resource_index(owner, handle)?;
		if let Some(id) = self.resources[index].active.take() {
			self.cancel(scheduler, id);
		}
		Ok(())
	}

	pub fn next_deadline(&self) -> Option<u64> {
		self.timers.iter().map(|timer| timer.spec.deadline).min()
	}

	/// Drain due timers at a scheduling boundary without dispatching callbacks
	/// between admissions. Once capacity is exhausted, each overdue periodic
	/// timer reports its remaining missed ticks in one result.
	pub fn service_due<T, J>(
		&mut self,
		scheduler: &mut Scheduler<T, J>,
		now: u64,
		mut payload: impl FnMut(TimerTick) -> T,
		mut report: impl FnMut(TimerExpiration<T>),
	) {
		while let Some(expiration) = self.pop_due(scheduler, now, &mut payload) {
			report(expiration);
		}
	}

	pub fn pop_due<T, J>(
		&mut self,
		scheduler: &mut Scheduler<T, J>,
		now: u64,
		payload: impl FnOnce(TimerTick) -> T,
	) -> Option<TimerExpiration<T>> {
		let index = self
			.timers
			.iter()
			.enumerate()
			.filter(|(_, timer)| timer.spec.deadline <= now)
			.min_by_key(|(_, timer)| timer.spec.deadline)?
			.0;
		let timer = &mut self.timers[index];
		let first = timer.spec.deadline;
		let latest = timer.spec.period.map_or(first, |period| {
			first + ((now - first) / period.get()) * period.get()
		});
		let tick = TimerTick {
			id: timer.id,
			owner: timer.spec.source.component,
			deadline: if timer.spec.coalescing { latest } else { first },
			timer_handle: self
				.resources
				.iter()
				.find(|resource| resource.active == Some(timer.id))
				.map(|resource| resource.handle),
		};
		let payload = payload(tick);
		let mut missed = 0;
		let admission = if let Some(period) = timer.spec.period {
			let mut handlers = Vec::new();
			let admission = if handlers
				.try_reserve_exact(timer.spec.handlers.len())
				.is_err()
			{
				Err(Rejected {
					reason: AdmissionError::OutOfMemory,
					payload,
				})
			} else {
				handlers.extend_from_slice(&timer.spec.handlers);
				scheduler.emit(timer.spec.source, payload, handlers, timer.spec.coalescing)
			};
			if admission.is_err() {
				missed = ((latest - first) / period.get()).saturating_add(1);
			}
			let consumed = if admission.is_err()
				|| timer.spec.coalescing
				|| matches!(admission, Ok(Admission::NoSubscribers))
			{
				latest
			} else {
				first
			};
			if let Some(next) = consumed.checked_add(period.get()) {
				timer.spec.deadline = next;
			} else {
				self.timers.remove(index);
			}
			admission
		} else {
			self.timers.remove(index);
			scheduler.complete_timer(tick.id, payload)
		};

		Some(TimerExpiration {
			tick,
			admission,
			missed,
		})
	}

	pub fn cancel<T, J>(&mut self, scheduler: &mut Scheduler<T, J>, id: TimerId) -> bool {
		let Some(index) = self.timers.iter().position(|timer| timer.id == id) else {
			return false;
		};

		let timer = self.timers.remove(index);
		if timer.spec.period.is_none() {
			scheduler.cancel_timer(id);
		}
		true
	}

	pub fn invalidate_component<T, J>(&mut self, scheduler: &mut Scheduler<T, J>, component: u64) {
		scheduler.invalidate_component(component);
		self.resources
			.retain(|resource| resource.owner != component);
		self.timers.retain_mut(|timer| {
			timer
				.spec
				.handlers
				.retain(|handler| handler.component != component);
			timer.spec.source.component != component
		});
	}

	pub(crate) fn remap_handlers<T, J>(
		&mut self,
		scheduler: &mut Scheduler<T, J>,
		mut map: impl FnMut(Handler) -> Option<usize>,
	) {
		scheduler.remap_handlers(&mut map);
		for resource in &mut self.resources {
			super::remap_handlers::remap(&mut resource.handlers, &mut map);
		}
		for timer in &mut self.timers {
			super::remap_handlers::remap(&mut timer.spec.handlers, &mut map);
		}
	}

	pub(crate) fn clear(&mut self) {
		self.timers.clear();
		self.resources.clear();
	}
}
