use alloc::{sync::Arc, vec::Vec};

use super::{
	ObjectStoreError, OwnedObject, object_store::EXTERNAL_LAYOUT, shared_budget::SharedBudget,
};

/// Allocates worker-owned values against the same budget as the live application.
#[derive(Clone, Debug)]
pub struct OwnedObjectAllocator {
	pub(super) budget: Arc<SharedBudget>,
}

impl OwnedObjectAllocator {
	pub(crate) fn owns(&self, object: &OwnedObject) -> bool {
		Arc::ptr_eq(&self.budget, &object.budget)
	}

	pub fn allocate(&self, layout: u32, size: usize) -> Result<OwnedObject, ObjectStoreError> {
		if layout == EXTERNAL_LAYOUT {
			return Err(ObjectStoreError::WrongLayout);
		}

		self.budget.reserve(1, size)?;
		let mut bytes = Vec::new();
		if bytes.try_reserve_exact(size).is_err() {
			self.budget.release(1, size);
			return Err(ObjectStoreError::OutOfMemory);
		}

		let charge = bytes.capacity();
		if charge > size
			&& let Err(error) = self.budget.reserve(0, charge - size)
		{
			drop(bytes);
			self.budget.release(1, size);
			return Err(error);
		}

		bytes.resize(size, 0);
		Ok(OwnedObject {
			layout,
			bytes,
			charge,
			budget: Arc::clone(&self.budget),
			charged: true,
		})
	}
}
