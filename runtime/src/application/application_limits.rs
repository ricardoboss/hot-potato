use crate::ExecutionLimits;

#[derive(Clone, Copy, Debug)]
pub struct ApplicationLimits {
	pub event_handlers: usize,
	pub native_jobs: usize,
	pub timers: usize,
	pub components: usize,
	pub component_depth: usize,
	pub objects: usize,
	pub object_bytes: usize,
	pub execution: ExecutionLimits,
}

impl Default for ApplicationLimits {
	fn default() -> Self {
		Self {
			event_handlers: 32,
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
