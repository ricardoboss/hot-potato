use alloc::vec::Vec;

use super::{Handler, JobId};

pub(super) struct JobReservation<J> {
	pub(super) id: JobId,
	pub(super) owner: u64,
	pub(super) rank: i32,
	pub(super) utc_deadline: Option<u64>,
	pub(super) running: bool,
	pub(super) canceled: bool,
	pub(super) handlers: Vec<Handler>,
	pub(super) task: Option<J>,
}
