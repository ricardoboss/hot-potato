use super::{Handler, TimerId};
use alloc::vec::Vec;

pub(super) struct TimerResource {
	pub handle: u64,
	pub owner: u64,
	pub handlers: Vec<Handler>,
	pub coalescing: bool,
	pub active: Option<TimerId>,
}
