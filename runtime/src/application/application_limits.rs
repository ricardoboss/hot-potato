use crate::ExecutionLimits;

#[derive(Clone, Copy, Debug)]
pub struct ApplicationLimits {
	pub event_handlers: usize,
	pub native_jobs: usize,
	pub timers: usize,
	pub execution: ExecutionLimits,
}
