use alloc::vec::Vec;

use super::{EventKey, Handler};

pub(super) struct PendingEvent<T> {
	pub(super) id: u64,
	pub(super) source: EventKey,
	pub(super) payload: Option<T>,
	pub(super) handlers: Vec<Handler>,
	pub(super) coalescing: bool,
	pub(super) started: bool,
}
