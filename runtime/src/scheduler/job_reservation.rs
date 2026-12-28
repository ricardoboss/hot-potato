use alloc::vec::Vec;

use super::{Handler, JobId};

pub(super) struct JobReservation {
	pub(super) id: JobId,
	pub(super) owner: u64,
	pub(super) handlers: Vec<Handler>,
}
