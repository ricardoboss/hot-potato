use alloc::vec::Vec;

use super::{EventKey, Handler};

pub(super) struct EventResource {
	pub source: EventKey,
	pub handlers: Vec<Handler>,
	pub coalescing: bool,
}
