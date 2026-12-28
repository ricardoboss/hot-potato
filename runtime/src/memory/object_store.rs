use alloc::{sync::Arc, vec::Vec};

use super::{
	ObjectHandle, ObjectStoreError, OwnedObject, detached_budget::DetachedBudget,
	object_entry::ObjectEntry,
};

const EXTERNAL_LAYOUT: u32 = u32::MAX - 2;

/// Bounded storage for application-owned packed objects. Handles never expose pointers.
pub struct ObjectStore {
	slots: Vec<Option<ObjectEntry>>,
	object_limit: usize,
	byte_limit: usize,
	objects: usize,
	bytes: usize,
	detached: Option<Arc<DetachedBudget>>,
}

impl ObjectStore {
	pub fn new(object_limit: usize, byte_limit: usize) -> Self {
		Self {
			slots: Vec::new(),
			object_limit,
			byte_limit,
			objects: 0,
			bytes: 0,
			detached: None,
		}
	}

	pub fn objects(&self) -> usize {
		self.objects + self.detached.as_ref().map_or(0, |budget| budget.objects())
	}

	/// Owned payload capacity, including retained external packed values; slot metadata is separately bounded.
	pub fn bytes(&self) -> usize {
		self.bytes + self.detached.as_ref().map_or(0, |budget| budget.bytes())
	}

	pub fn allocate(
		&mut self,
		owner: u64,
		layout: u32,
		size: usize,
	) -> Result<ObjectHandle, ObjectStoreError> {
		self.allocate_entry(owner, layout, size, false)
	}

	/// Account for packed storage transferred from the store into a live component.
	/// Its owner invalidation releases the charge without duplicating payload bytes.
	pub(crate) fn reserve_external(
		&mut self,
		owner: u64,
		size: usize,
	) -> Result<(), ObjectStoreError> {
		if size != 0 {
			self.allocate_entry(owner, EXTERNAL_LAYOUT, size, true)?;
		}
		Ok(())
	}

	fn allocate_entry(
		&mut self,
		owner: u64,
		layout: u32,
		size: usize,
		external: bool,
	) -> Result<ObjectHandle, ObjectStoreError> {
		if self.objects() >= self.object_limit {
			return Err(ObjectStoreError::ObjectLimit);
		}
		if size > self.byte_limit - self.bytes() {
			return Err(ObjectStoreError::ByteLimit);
		}

		let index = self
			.slots
			.iter()
			.position(Option::is_none)
			.unwrap_or(self.slots.len());
		if index == self.slots.len() {
			self.slots
				.try_reserve_exact(1)
				.map_err(|_| ObjectStoreError::OutOfMemory)?;
		}

		let mut bytes = Vec::new();
		if !external {
			bytes
				.try_reserve_exact(size)
				.map_err(|_| ObjectStoreError::OutOfMemory)?;
			bytes.resize(size, 0);
		}
		let charge = if external { size } else { bytes.capacity() };
		if charge > self.byte_limit - self.bytes() {
			return Err(ObjectStoreError::ByteLimit);
		}

		let handle = ObjectHandle::allocate(index)?;
		self.bytes += charge;
		self.objects += 1;
		let entry = Some(ObjectEntry {
			handle,
			owner,
			layout,
			bytes,
			charge,
		});
		if index == self.slots.len() {
			self.slots.push(entry);
		} else {
			self.slots[index] = entry;
		}

		Ok(handle)
	}

	pub fn read(
		&self,
		handle: ObjectHandle,
		owner: u64,
		layout: u32,
	) -> Result<&[u8], ObjectStoreError> {
		Ok(&self.entry(handle, owner, layout)?.bytes)
	}

	pub fn write(
		&mut self,
		handle: ObjectHandle,
		owner: u64,
		layout: u32,
	) -> Result<&mut [u8], ObjectStoreError> {
		self.entry(handle, owner, layout)?;

		Ok(&mut self.slots[handle.index()]
			.as_mut()
			.expect("checked handle")
			.bytes)
	}

	pub fn transfer(
		&mut self,
		handle: ObjectHandle,
		owner: u64,
		layout: u32,
		new_owner: u64,
	) -> Result<(), ObjectStoreError> {
		self.entry(handle, owner, layout)?;
		self.slots[handle.index()]
			.as_mut()
			.expect("checked handle")
			.owner = new_owner;

		Ok(())
	}

	/// Move the packed allocation into a queue or worker without copying it.
	/// The previous handle becomes invalid; dropping the value returns its budget.
	pub fn detach(
		&mut self,
		handle: ObjectHandle,
		owner: u64,
		layout: u32,
	) -> Result<OwnedObject, ObjectStoreError> {
		let entry = self.entry(handle, owner, layout)?;
		if entry.layout == EXTERNAL_LAYOUT || entry.charge != entry.bytes.capacity() {
			return Err(ObjectStoreError::WrongLayout);
		}

		let budget = Arc::clone(self.detached.get_or_insert_with(Default::default));
		let entry = self.slots[handle.index()].take().expect("checked handle");
		budget.charge(entry.charge);
		self.objects -= 1;
		self.bytes -= entry.charge;
		Ok(OwnedObject {
			layout,
			bytes: entry.bytes,
			charge: entry.charge,
			budget,
		})
	}

	/// Return an allocation to its original budget under a fresh checked handle.
	/// Failure leaves ownership with the caller.
	pub fn attach(
		&mut self,
		mut object: OwnedObject,
		owner: u64,
	) -> Result<ObjectHandle, (ObjectStoreError, OwnedObject)> {
		if self
			.detached
			.as_ref()
			.is_none_or(|budget| !Arc::ptr_eq(budget, &object.budget))
		{
			return Err((ObjectStoreError::WrongOwner, object));
		}

		let index = self
			.slots
			.iter()
			.position(Option::is_none)
			.unwrap_or(self.slots.len());
		if index == self.slots.len() && self.slots.try_reserve_exact(1).is_err() {
			return Err((ObjectStoreError::OutOfMemory, object));
		}

		let handle = match ObjectHandle::allocate(index) {
			Ok(handle) => handle,
			Err(error) => return Err((error, object)),
		};
		let entry = Some(ObjectEntry {
			handle,
			owner,
			layout: object.layout,
			bytes: core::mem::take(&mut object.bytes),
			charge: object.charge,
		});
		self.objects += 1;
		self.bytes += object.charge;
		if index == self.slots.len() {
			self.slots.push(entry);
		} else {
			self.slots[index] = entry;
		}

		Ok(handle)
	}

	pub fn resize(
		&mut self,
		handle: ObjectHandle,
		owner: u64,
		layout: u32,
		size: usize,
	) -> Result<(), ObjectStoreError> {
		let entry = self.entry(handle, owner, layout)?;
		let old_capacity = entry.bytes.capacity();
		if entry.charge != old_capacity {
			return Err(ObjectStoreError::WrongLayout);
		}
		if size <= old_capacity {
			self.slots[handle.index()]
				.as_mut()
				.expect("checked handle")
				.bytes
				.resize(size, 0);

			return Ok(());
		}

		let available = self.byte_limit - (self.bytes() - old_capacity);
		if size > available {
			return Err(ObjectStoreError::ByteLimit);
		}

		let requested = size.max(old_capacity.saturating_mul(2)).min(available);
		let mut bytes = Vec::new();
		bytes
			.try_reserve_exact(requested)
			.map_err(|_| ObjectStoreError::OutOfMemory)?;
		if bytes.capacity() > available {
			return Err(ObjectStoreError::ByteLimit);
		}

		bytes.extend_from_slice(&entry.bytes);
		bytes.resize(size, 0);
		self.bytes = self.bytes - old_capacity + bytes.capacity();
		let entry = self.slots[handle.index()].as_mut().expect("checked handle");
		entry.charge = bytes.capacity();
		entry.bytes = bytes;

		Ok(())
	}

	pub fn release(
		&mut self,
		handle: ObjectHandle,
		owner: u64,
		layout: u32,
	) -> Result<(), ObjectStoreError> {
		let _ = self.take(handle, owner, layout)?;
		Ok(())
	}

	pub(crate) fn take(
		&mut self,
		handle: ObjectHandle,
		owner: u64,
		layout: u32,
	) -> Result<Vec<u8>, ObjectStoreError> {
		self.entry(handle, owner, layout)?;
		let entry = self.slots[handle.index()].take().expect("checked handle");
		self.objects -= 1;
		self.bytes -= entry.charge;
		Ok(entry.bytes)
	}

	pub fn release_owner(&mut self, owner: u64) {
		for slot in &mut self.slots {
			if slot.as_ref().is_some_and(|entry| entry.owner == owner) {
				let entry = slot.take().expect("matching owner");
				self.objects -= 1;
				self.bytes -= entry.charge;
			}
		}
	}

	pub fn clear(&mut self) {
		self.slots.clear();
		self.objects = 0;
		self.bytes = 0;
	}

	fn entry(
		&self,
		handle: ObjectHandle,
		owner: u64,
		layout: u32,
	) -> Result<&ObjectEntry, ObjectStoreError> {
		let entry = self
			.slots
			.get(handle.index())
			.and_then(Option::as_ref)
			.filter(|entry| entry.handle == handle)
			.ok_or(ObjectStoreError::InvalidHandle)?;
		if entry.owner != owner {
			return Err(ObjectStoreError::WrongOwner);
		}
		if entry.layout != layout {
			return Err(ObjectStoreError::WrongLayout);
		}

		Ok(entry)
	}
}

#[cfg(test)]
mod tests {
	use super::*;

	#[test]
	fn retained_external_configuration_counts_against_the_same_object_budget() {
		let mut store = ObjectStore::new(2, 12);
		store.reserve_external(1, 8).unwrap();
		assert_eq!((store.objects(), store.bytes()), (1, 8));
		assert_eq!(store.allocate(2, 1, 5), Err(ObjectStoreError::ByteLimit));
		let handle = store.allocate(2, 1, 4).unwrap();
		assert_eq!(
			store.resize(handle, 2, 1, 5),
			Err(ObjectStoreError::ByteLimit)
		);
		store.release_owner(1);
		assert_eq!((store.objects(), store.bytes()), (1, 4));
		store.resize(handle, 2, 1, 8).unwrap();
		assert_eq!(store.bytes(), 8);
		store.release_owner(2);
		assert_eq!((store.objects(), store.bytes()), (0, 0));
	}
}
