use super::TimerId;

#[derive(Clone, Copy, Debug, Eq, PartialEq)]
pub struct TimerTick {
	pub id: TimerId,
	pub owner: u64,
	pub deadline: u64,
}
