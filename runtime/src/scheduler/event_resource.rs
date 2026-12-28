use alloc::vec::Vec;

use super::{EventKey, Handler};

pub(super) struct EventResource<D> {
	pub source: EventKey,
	pub data: D,
	pub handlers: Vec<Handler>,
	pub coalescing: bool,
}
