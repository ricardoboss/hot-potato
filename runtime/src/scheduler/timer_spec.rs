use alloc::vec::Vec;
use core::num::NonZeroU64;

use super::{EventKey, Handler};

pub struct TimerSpec {
	pub source: EventKey,
	pub deadline: u64,
	pub period: Option<NonZeroU64>,
	pub handlers: Vec<Handler>,
	pub coalescing: bool,
}
