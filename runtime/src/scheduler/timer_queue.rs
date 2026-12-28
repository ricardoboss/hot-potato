use alloc::{collections::TryReserveError, vec::Vec};
use core::num::NonZeroU64;

use super::{AdmissionError, TimerId, TimerTick, timer::Timer};

/// Runtime-owned monotonic deadlines; the platform adapter supplies the clock.
pub struct TimerQueue {
	timers: Vec<Timer>,
	capacity: usize,
	next_id: u64,
}

impl TimerQueue {
	pub fn new(capacity: usize) -> Result<Self, TryReserveError> {
		let mut timers = Vec::new();
		timers.try_reserve_exact(capacity)?;

		Ok(Self {
			timers,
			capacity,
			next_id: 0,
		})
	}

	pub fn schedule(
		&mut self,
		owner: u64,
		deadline: u64,
		period: Option<NonZeroU64>,
	) -> Result<TimerId, AdmissionError> {
		if self.timers.len() >= self.capacity {
			return Err(AdmissionError::TimerQueueFull);
		}

		let id = TimerId(self.next_id);
		self.next_id += 1;
		self.timers.push(Timer {
			id,
			owner,
			deadline,
			period,
		});

		Ok(id)
	}

	pub fn next_deadline(&self) -> Option<u64> {
		self.timers.iter().map(|timer| timer.deadline).min()
	}

	/// Return one expiration in deadline order. The caller admits it to the event queue.
	/// A periodic deadline advances from the previous deadline, not callback completion.
	pub fn pop_due(&mut self, now: u64) -> Option<TimerTick> {
		let index = self
			.timers
			.iter()
			.enumerate()
			.filter(|(_, timer)| timer.deadline <= now)
			.min_by_key(|(_, timer)| timer.deadline)?
			.0;
		let timer = &mut self.timers[index];
		let tick = TimerTick {
			id: timer.id,
			owner: timer.owner,
			deadline: timer.deadline,
		};

		if let Some(next) = timer
			.period
			.and_then(|period| timer.deadline.checked_add(period.get()))
		{
			timer.deadline = next;
		} else {
			self.timers.remove(index);
		}

		Some(tick)
	}

	pub fn cancel(&mut self, id: TimerId) -> bool {
		let Some(index) = self.timers.iter().position(|timer| timer.id == id) else {
			return false;
		};

		self.timers.remove(index);

		true
	}

	pub fn invalidate_component(&mut self, owner: u64) {
		self.timers.retain(|timer| timer.owner != owner);
	}

	pub fn clear(&mut self) {
		self.timers.clear();
	}
}
