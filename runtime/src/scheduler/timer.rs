use core::num::NonZeroU64;

use super::TimerId;

pub(super) struct Timer {
	pub(super) id: TimerId,
	pub(super) owner: u64,
	pub(super) deadline: u64,
	pub(super) period: Option<NonZeroU64>,
}
