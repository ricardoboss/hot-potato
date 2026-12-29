use crate::ExecutionLimits;

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub struct ApplicationLimits {
	pub event_handlers: usize,
	pub event_sources: usize,
	pub event_subscriptions: usize,
	pub native_jobs: usize,
	pub timers: usize,
	pub components: usize,
	pub component_depth: usize,
	pub objects: usize,
	pub object_bytes: usize,
	pub execution: ExecutionLimits,
}

impl ApplicationLimits {
	pub const COUNT: usize = 13;

	pub(crate) fn values(self) -> [usize; Self::COUNT] {
		[
			self.event_handlers,
			self.event_sources,
			self.event_subscriptions,
			self.native_jobs,
			self.timers,
			self.components,
			self.component_depth,
			self.objects,
			self.object_bytes,
			self.execution.instructions,
			self.execution.call_depth,
			self.execution.stack_values,
			self.execution.local_bytes,
		]
	}

	pub(crate) fn set(&mut self, id: u8, value: u32) -> Result<(), &'static str> {
		let maximum = Self::default();
		let value = usize::try_from(value).map_err(|_| "invalid application limit")?;
		let slot = match id {
			1 => &mut self.event_handlers,
			2 => &mut self.event_sources,
			3 => &mut self.event_subscriptions,
			4 => &mut self.native_jobs,
			5 => &mut self.timers,
			6 => &mut self.components,
			7 => &mut self.component_depth,
			8 => &mut self.objects,
			9 => &mut self.object_bytes,
			10 => &mut self.execution.instructions,
			11 => &mut self.execution.call_depth,
			12 => &mut self.execution.stack_values,
			13 => &mut self.execution.local_bytes,
			_ => return Err("unknown application resource limit"),
		};
		if value > maximum.values()[usize::from(id) - 1] {
			return Err("application resource limit exceeds device maximum");
		}
		if value == 0 && matches!(id, 6 | 7 | 10..=13) {
			return Err("application resource limit must be positive");
		}

		*slot = value;
		Ok(())
	}
}

impl Default for ApplicationLimits {
	fn default() -> Self {
		Self {
			event_handlers: 32,
			event_sources: 16,
			event_subscriptions: 32,
			native_jobs: 4,
			timers: 16,
			components: 16,
			component_depth: 8,
			objects: 64,
			object_bytes: 8 * 1024,
			execution: ExecutionLimits::default(),
		}
	}
}
