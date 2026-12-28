use alloc::vec::Vec;

use super::{EventKey, Handler, TimerId};

pub(super) struct TimerReservation {
	pub(super) id: TimerId,
	pub(super) source: EventKey,
	pub(super) handlers: Vec<Handler>,
}
