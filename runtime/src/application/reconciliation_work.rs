use alloc::{collections::TryReserveError, vec::Vec};

use super::reconciliation_frame::ReconciliationFrame;

pub(super) struct ReconciliationWork<T, K, C, S> {
	pub(super) frames: Vec<ReconciliationFrame<T, K, C, S>>,
	pub(super) remaining: usize,
}

impl<T, K, C, S> ReconciliationWork<T, K, C, S> {
	pub(super) fn try_new(capacity: usize, remaining: usize) -> Result<Self, TryReserveError> {
		let mut frames = Vec::new();
		frames.try_reserve_exact(capacity)?;
		Ok(Self { frames, remaining })
	}
}
