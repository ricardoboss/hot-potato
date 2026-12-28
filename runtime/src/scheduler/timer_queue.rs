use alloc::{collections::TryReserveError, vec::Vec};

use super::{
	Admission, AdmissionError, Handler, Rejected, Scheduler, TimerExpiration, TimerId, TimerSpec,
	TimerTick, timer::Timer,
};

/// Runtime-owned monotonic deadlines; accepted one-shots reserve all subscribers.
pub struct TimerQueue {
	timers: Vec<Timer>,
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
			capacity,
			generation: super::generation::next_generation(),
			next_id: 0,
		})
	}

	pub fn schedule<T>(
		&mut self,
		scheduler: &mut Scheduler<T>,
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

	pub fn next_deadline(&self) -> Option<u64> {
		self.timers.iter().map(|timer| timer.spec.deadline).min()
	}

	/// Drain due timers at a scheduling boundary without dispatching callbacks
	/// between admissions. Once capacity is exhausted, each overdue periodic
	/// timer reports its remaining missed ticks in one result.
	pub fn service_due<T>(
		&mut self,
		scheduler: &mut Scheduler<T>,
		now: u64,
		mut payload: impl FnMut(TimerTick) -> T,
		mut report: impl FnMut(TimerExpiration<T>),
	) {
		while let Some(expiration) = self.pop_due(scheduler, now, &mut payload) {
			report(expiration);
		}
	}

	pub fn pop_due<T>(
		&mut self,
		scheduler: &mut Scheduler<T>,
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

	pub fn cancel<T>(&mut self, scheduler: &mut Scheduler<T>, id: TimerId) -> bool {
		let Some(index) = self.timers.iter().position(|timer| timer.id == id) else {
			return false;
		};

		let timer = self.timers.remove(index);
		if timer.spec.period.is_none() {
			scheduler.cancel_timer(id);
		}
		true
	}

	pub fn invalidate_component<T>(&mut self, scheduler: &mut Scheduler<T>, component: u64) {
		scheduler.invalidate_component(component);
		self.timers.retain_mut(|timer| {
			timer
				.spec
				.handlers
				.retain(|handler| handler.component != component);
			timer.spec.source.component != component
		});
	}

	pub(crate) fn remap_handlers<T>(
		&mut self,
		scheduler: &mut Scheduler<T>,
		mut map: impl FnMut(Handler) -> Option<usize>,
	) {
		scheduler.remap_handlers(&mut map);
		for timer in &mut self.timers {
			super::remap_handlers::remap(&mut timer.spec.handlers, &mut map);
		}
	}

	pub(crate) fn clear(&mut self) {
		self.timers.clear();
	}
}
