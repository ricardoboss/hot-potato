use super::{TimerId, TimerSpec};

pub(super) struct Timer {
	pub(super) id: TimerId,
	pub(super) spec: TimerSpec,
}
