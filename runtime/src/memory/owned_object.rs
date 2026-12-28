use alloc::{sync::Arc, vec::Vec};

use super::shared_budget::SharedBudget;

/// An allocation moved out of the checked store, retaining its original budget
/// charge until transferred back or destroyed, even across a worker thread.
#[derive(Debug)]
pub struct OwnedObject {
	pub(super) layout: u32,
	pub(super) bytes: Vec<u8>,
	pub(super) charge: usize,
	pub(super) budget: Arc<SharedBudget>,
	pub(super) charged: bool,
}

impl OwnedObject {
	pub fn layout(&self) -> u32 {
		self.layout
	}

	pub fn bytes(&self) -> &[u8] {
		&self.bytes
	}

	pub fn bytes_mut(&mut self) -> &mut [u8] {
		&mut self.bytes
	}
}

impl Drop for OwnedObject {
	fn drop(&mut self) {
		drop(core::mem::take(&mut self.bytes));
		if self.charged {
			self.budget.release(1, self.charge);
		}
	}
}
