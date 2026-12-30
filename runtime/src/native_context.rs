use crate::{
	ScalarType,
	application::{InlineEventRegistry, NativeJob, OwnedPayload, RebuildRequests, RuntimeEvent},
	memory::{BORROW_OWNER, ObjectHandle, ObjectStore, ObjectStoreError, TEMP_OWNER},
	scheduler::{
		AdmissionError, Handler, PayloadAccess, Scheduler, TimerError, TimerQueue, TimerTick,
	},
};
use core::num::NonZeroU64;

/// Restricted runtime services for a native binding, scoped to the current component.
pub struct NativeContext<'a> {
	owner: u64,
	now: u64,
	tick: Option<TimerTick>,
	description: &'a [u8],
	borrowed_payload: Option<(&'a OwnedPayload, PayloadAccess)>,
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
			borrowed_payload: None,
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

	pub(crate) fn value_parts(
		&mut self,
	) -> (&mut ObjectStore, Option<(&OwnedPayload, PayloadAccess)>) {
		(self.objects, self.borrowed_payload)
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

	pub(crate) fn for_borrowed_payload(
		mut self,
		payload: &'a OwnedPayload,
		access: PayloadAccess,
	) -> Self {
		self.borrowed_payload = Some((payload, access));
		self
	}

	pub(crate) fn object_owner(
		&self,
		handle: ObjectHandle,
		access: PayloadAccess,
	) -> Result<u64, &'static str> {
		if let Some((payload, allowed)) = self.borrowed_payload
			&& payload.contains_handle(handle)
		{
			if access == PayloadAccess::Move
				|| (access == PayloadAccess::Mutable && allowed == PayloadAccess::Read)
			{
				return Err("borrowed event payload access violation");
			}

			return Ok(BORROW_OWNER);
		}

		Ok(TEMP_OWNER)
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

	pub(crate) fn schedule_job(
		&mut self,
		binding: &'static crate::NativeBinding,
		completions: &[u8],
		schedule: (i32, Option<u64>),
		request: &mut [u64],
		ranks: &[u64],
		max_words: usize,
	) -> Result<u8, &'static str> {
		let (rank, utc_deadline) = schedule;
		const MAX_CALENDAR_MILLISECONDS: u64 = 253_402_300_799_999;
		if utc_deadline.is_some_and(|deadline| deadline > MAX_CALENDAR_MILLISECONDS) {
			return Ok(4);
		}
		let mut handlers = alloc::vec::Vec::new();
		if handlers.try_reserve_exact(ranks.len()).is_err() {
			return Ok(3);
		}

		let width = if binding.job_only() { 3 } else { 2 };
		for (encoded, &rank) in completions.chunks_exact(width).zip(ranks) {
			handlers.push(Handler {
				component: self.owner,
				function: usize::from(u16::from_le_bytes([encoded[0], encoded[1]])),
				rank: rank as i32,
				access: if width == 3 {
					PayloadAccess::try_from(encoded[2])?
				} else {
					PayloadAccess::Read
				},
			});
		}

		let task = if binding.job_only() {
			let payload = match OwnedPayload::capture_typed(
				self.objects,
				TEMP_OWNER,
				binding.parameters,
				request,
			) {
				Ok(payload) => payload,
				Err(ObjectStoreError::OutOfMemory) => return Ok(3),
				Err(error) => return Err(error.message()),
			};
			let allocator = self.objects.detached_allocator();
			match NativeJob::prepare_owned(binding, payload, allocator, max_words) {
				Ok(task) => task,
				Err(rejected) => {
					self.restore_job_request(rejected.payload, request)?;
					return Self::job_error(rejected.reason);
				},
			}
		} else {
			let mut arguments = alloc::vec::Vec::new();
			if arguments.try_reserve_exact(request.len()).is_err() {
				return Ok(3);
			}

			arguments.extend_from_slice(request);
			match NativeJob::prepare(binding, arguments, max_words) {
				Ok(task) => task,
				Err(rejected) => return Self::job_error(rejected.reason),
			}
		};

		match self
			.scheduler
			.submit_job_at(self.owner, rank, task, handlers, utc_deadline)
		{
			Ok(_) => {
				for (ty, word) in binding.parameters.iter().zip(request) {
					if ty.is_owned_handle_slot() {
						*word = 0;
					}
				}
				Ok(0)
			},
			Err(rejected) => {
				if binding.job_only() {
					self.restore_job_request(rejected.payload.recover_request(), request)?;
				}
				Self::job_error(rejected.reason)
			},
		}
	}

	fn restore_job_request(
		&mut self,
		mut payload: OwnedPayload,
		request: &mut [u64],
	) -> Result<(), &'static str> {
		payload
			.attach(self.objects, TEMP_OWNER)
			.map_err(ObjectStoreError::message)?;
		request.copy_from_slice(payload.words());
		Ok(())
	}

	fn job_error(error: AdmissionError) -> Result<u8, &'static str> {
		match error {
			AdmissionError::QueueFull => Ok(1),
			AdmissionError::JobQueueFull => Ok(2),
			AdmissionError::OutOfMemory => Ok(3),
			_ => Err("invalid native job submission"),
		}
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

	pub(crate) fn emit_owned_event(
		&mut self,
		event: u16,
		layout: &[u8],
		words: &mut [u64],
	) -> Result<u8, &'static str> {
		let clear_handles = |words: &mut [u64]| {
			for (&raw, bits) in layout.iter().zip(words) {
				if ScalarType::try_from(raw).is_ok_and(ScalarType::is_owned_handle_slot) {
					*bits = 0;
				}
			}
		};
		let Some(handle) = self
			.events
			.find(self.owner, |layout| layout.declaration == Some(event))
		else {
			OwnedPayload::discard(self.objects, TEMP_OWNER, layout, words)
				.map_err(ObjectStoreError::message)?;
			clear_handles(words);
			return Ok(0);
		};

		if self.events.data(self.owner, handle).is_none_or(|data| {
			data.words.len() != layout.len()
				|| data
					.words
					.iter()
					.zip(layout)
					.any(|(&kind, &raw)| kind as u8 != raw)
		}) {
			return Err("invalid owned event layout");
		}

		let payload = match OwnedPayload::capture(self.objects, TEMP_OWNER, layout, words) {
			Ok(payload) => payload,
			Err(ObjectStoreError::OutOfMemory) => return Ok(2),
			Err(error) => return Err(error.message()),
		};
		match self.events.emit(
			self.scheduler,
			self.owner,
			handle,
			RuntimeEvent::Owned(payload),
		) {
			Ok(_) => {
				clear_handles(words);
				Ok(0)
			},
			Err(rejected) => {
				let RuntimeEvent::Owned(mut payload) = rejected.payload else {
					return Err("invalid owned event rejection");
				};
				payload
					.attach(self.objects, TEMP_OWNER)
					.map_err(ObjectStoreError::message)?;
				words.copy_from_slice(payload.words());
				match rejected.reason {
					AdmissionError::QueueFull => Ok(1),
					AdmissionError::OutOfMemory => Ok(2),
					_ => Err("invalid event admission"),
				}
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
