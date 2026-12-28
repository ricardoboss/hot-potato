use super::{Admission, Rejected, TimerTick};

#[derive(Debug)]
pub struct TimerExpiration<T> {
	pub tick: TimerTick,
	pub admission: Result<Admission, Rejected<T>>,
	/// Number of elapsed ticks rejected together by the scheduler.
	/// Intentional coalescing is not a rejection.
	pub missed: u64,
}
