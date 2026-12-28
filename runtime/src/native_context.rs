use crate::{
	application::{InlineEventRegistry, NativeJob, RebuildRequests, RuntimeEvent},
	memory::ObjectStore,
	scheduler::{Scheduler, TimerError, TimerQueue, TimerTick},
};
use core::num::NonZeroU64;

/// Restricted runtime services for a native binding, scoped to the current component.
pub struct NativeContext<'a> {
	owner: u64,
	now: u64,
	tick: Option<TimerTick>,
	description: &'a [u8],
	timers: &'a mut TimerQueue,
	scheduler: &'a mut Scheduler<RuntimeEvent, NativeJob>,
	objects: &'a mut ObjectStore,
	rebuilds: &'a mut RebuildRequests,
	events: &'a mut InlineEventRegistry,
}

impl<'a> NativeContext<'a> {
	pub(crate) fn new(
		owner: u64,
		now: u64,
		timers: &'a mut TimerQueue,
		scheduler: &'a mut Scheduler<RuntimeEvent, NativeJob>,
		objects: &'a mut ObjectStore,
		rebuilds: &'a mut RebuildRequests,
		events: &'a mut InlineEventRegistry,
	) -> Self {
		Self {
			owner,
			now,
			tick: None,
			description: &[],
			timers,
			scheduler,
			objects,
			rebuilds,
			events,
		}
	}

	pub(crate) fn objects(&mut self) -> &mut ObjectStore {
		self.objects
	}

	pub(crate) fn objects_ref(&self) -> &ObjectStore {
		self.objects
	}

	pub(crate) fn for_description(mut self, configuration: &'a [u8]) -> Self {
		self.description = configuration;
		self
	}

	pub(crate) fn description(&self) -> &[u8] {
		self.description
	}

	pub(crate) fn for_tick(mut self, tick: TimerTick) -> Self {
		self.tick = Some(tick);
		self
	}

	pub fn tick_timer(&self, deadline: u64) -> Result<u64, &'static str> {
		self.tick
			.filter(|tick| tick.owner == self.owner && tick.deadline == deadline)
			.and_then(|tick| tick.timer_handle)
			.ok_or("tick has no component-owned timer")
	}

	pub(crate) fn emit_event(&mut self, event: u16, words: &[u64]) -> Result<u8, &'static str> {
		let Some(handle) = self
			.events
			.find(self.owner, |layout| layout.declaration == Some(event))
		else {
			return Ok(0);
		};

		if self.events.data(self.owner, handle).is_none_or(|layout| {
			layout.words.len() != words.len()
				|| !layout
					.words
					.iter()
					.zip(words)
					.all(|(&ty, &bits)| ty.valid_bits(bits))
		}) {
			return Err("invalid event payload");
		}

		let mut payload = alloc::vec::Vec::new();
		if payload.try_reserve_exact(words.len()).is_err() {
			return Ok(2);
		}
		payload.extend_from_slice(words);

		match self.events.emit(
			self.scheduler,
			self.owner,
			handle,
			RuntimeEvent::Inline(payload),
		) {
			Ok(_) => Ok(0),
			Err(rejected) => match rejected.reason {
				crate::scheduler::AdmissionError::QueueFull => Ok(1),
				crate::scheduler::AdmissionError::OutOfMemory => Ok(2),
				_ => Err("invalid event admission"),
			},
		}
	}

	pub fn request_rebuild(&mut self) -> Result<(), &'static str> {
		self.rebuilds.request(self.owner)
	}

	pub fn component(&self) -> u64 {
		self.owner
	}

	pub fn monotonic_ms(&self) -> u64 {
		self.now
	}

	pub fn create_timer(&mut self, coalescing: bool) -> Result<u64, TimerError> {
		self.timers.create_resource(self.owner, coalescing)
	}

	pub fn subscribe_timer(
		&mut self,
		handle: u64,
		function: usize,
		rank: i32,
	) -> Result<(), TimerError> {
		self.timers
			.subscribe_resource(self.scheduler, self.owner, handle, function, rank)
	}

	pub fn unsubscribe_timer(&mut self, handle: u64, function: usize) -> Result<(), TimerError> {
		self.timers
			.unsubscribe_resource(self.owner, handle, function)
	}

	pub fn arm_timer(&mut self, handle: u64, delay: u64, periodic: bool) -> Result<(), TimerError> {
		let deadline = self
			.now
			.checked_add(delay)
			.ok_or(TimerError::InvalidDuration)?;
		let period = if periodic {
			Some(NonZeroU64::new(delay).ok_or(TimerError::InvalidDuration)?)
		} else {
			None
		};
		self.timers
			.arm_resource(self.scheduler, self.owner, handle, deadline, period)
	}

	pub fn cancel_timer(&mut self, handle: u64) -> Result<(), TimerError> {
		self.timers
			.cancel_resource(self.scheduler, self.owner, handle)
	}
}
