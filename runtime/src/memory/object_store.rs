use alloc::{sync::Arc, vec::Vec};

use super::{
	ObjectHandle, ObjectStoreError, OwnedObject, OwnedObjectAllocator, object_entry::ObjectEntry,
	shared_budget::SharedBudget,
};

pub(super) const EXTERNAL_LAYOUT: u32 = u32::MAX - 2;

/// Bounded storage for application-owned packed objects. Handles never expose pointers.
pub struct ObjectStore {
	slots: Vec<Option<ObjectEntry>>,
	object_limit: usize,
	byte_limit: usize,
	objects: usize,
	bytes: usize,
	shared: Option<Arc<SharedBudget>>,
}

impl ObjectStore {
	pub fn new(object_limit: usize, byte_limit: usize) -> Self {
		Self {
			slots: Vec::new(),
			object_limit,
			byte_limit,
			objects: 0,
			bytes: 0,
			shared: None,
		}
	}

	pub fn objects(&self) -> usize {
		self.shared
			.as_ref()
			.map_or(self.objects, |budget| budget.objects())
	}

	/// Owned payload capacity, including retained external packed values; slot metadata is separately bounded.
	pub fn bytes(&self) -> usize {
		self.shared
			.as_ref()
			.map_or(self.bytes, |budget| budget.bytes())
	}

	/// Provide a worker with allocation access but no live object handles or component state.
	pub fn detached_allocator(&mut self) -> OwnedObjectAllocator {
		OwnedObjectAllocator {
			budget: Arc::clone(self.shared.get_or_insert_with(|| {
				Arc::new(SharedBudget::new(
					self.object_limit,
					self.byte_limit,
					self.objects,
					self.bytes,
				))
			})),
		}
	}

	pub(crate) fn temporary_store(&mut self) -> Self {
		let mut store = Self::new(self.object_limit, self.byte_limit);
		store.shared = Some(self.detached_allocator().budget);
		store
	}

	fn reserve_charge(&self, objects: usize, bytes: usize) -> Result<(), ObjectStoreError> {
		if let Some(budget) = &self.shared {
			return budget.reserve(objects, bytes);
		}

		if objects > self.object_limit - self.objects {
			return Err(ObjectStoreError::ObjectLimit);
		}
		if bytes > self.byte_limit - self.bytes {
			return Err(ObjectStoreError::ByteLimit);
		}

		Ok(())
	}

	fn reserve_extra(&self, reserved: usize, actual: usize) -> Result<(), ObjectStoreError> {
		if let Some(budget) = &self.shared {
			return budget.reserve(0, actual - reserved);
		}
		if actual > self.byte_limit - self.bytes {
			return Err(ObjectStoreError::ByteLimit);
		}

		Ok(())
	}

	fn release_charge(&self, objects: usize, bytes: usize) {
		if let Some(budget) = &self.shared {
			budget.release(objects, bytes);
		}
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

		let handle = ObjectHandle::allocate(index)?;
		self.reserve_charge(1, size)?;
		let mut bytes = Vec::new();
		if !external && bytes.try_reserve_exact(size).is_err() {
			self.release_charge(1, size);
			return Err(ObjectStoreError::OutOfMemory);
		}

		let charge = if external { size } else { bytes.capacity() };
		if charge > size
			&& let Err(error) = self.reserve_extra(size, charge)
		{
			drop(bytes);
			self.release_charge(1, size);
			return Err(error);
		}

		if !external {
			bytes.resize(size, 0);
		}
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

	/// Duplicate a checked allocation without allocating an uncharged temporary buffer.
	pub(crate) fn clone_allocation(
		&mut self,
		handle: ObjectHandle,
		owner: u64,
		layout: u32,
		new_owner: u64,
	) -> Result<ObjectHandle, ObjectStoreError> {
		let size = self.entry(handle, owner, layout)?.bytes.len();
		let copy = self.allocate(new_owner, layout, size)?;
		let source = handle.index();
		let target = copy.index();
		let (source, target) = if source < target {
			let (before, after) = self.slots.split_at_mut(target);
			(&before[source], &mut after[0])
		} else {
			let (before, after) = self.slots.split_at_mut(source);
			(&after[0], &mut before[target])
		};
		let source = source.as_ref().expect("checked allocation");
		let target = target.as_mut().expect("new allocation");
		target.bytes.copy_from_slice(&source.bytes);
		Ok(copy)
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

		let budget = self.detached_allocator().budget;
		let entry = self.slots[handle.index()].take().expect("checked handle");
		self.objects -= 1;
		self.bytes -= entry.charge;
		Ok(OwnedObject {
			layout,
			bytes: entry.bytes,
			charge: entry.charge,
			budget,
			charged: true,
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
			.shared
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
		object.charged = false;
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
		let growth = requested - old_capacity;
		self.reserve_charge(0, growth)?;
		let mut bytes = Vec::new();
		if bytes.try_reserve_exact(requested).is_err() {
			self.release_charge(0, growth);
			return Err(ObjectStoreError::OutOfMemory);
		}

		if bytes.capacity() > requested
			&& let Err(error) = self.reserve_extra(growth, bytes.capacity() - old_capacity)
		{
			drop(bytes);
			self.release_charge(0, growth);
			return Err(error);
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
		self.entry(handle, owner, layout)?;
		let entry = self.slots[handle.index()].take().expect("checked handle");
		let charge = entry.charge;
		drop(entry);
		self.objects -= 1;
		self.bytes -= charge;
		self.release_charge(1, charge);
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
		self.release_charge(1, entry.charge);
		Ok(entry.bytes)
	}

	pub fn release_owner(&mut self, owner: u64) {
		for slot in &mut self.slots {
			if slot.as_ref().is_some_and(|entry| entry.owner == owner) {
				let entry = slot.take().expect("matching owner");
				self.objects -= 1;
				self.bytes -= entry.charge;
				let charge = entry.charge;
				drop(entry);
				if let Some(budget) = &self.shared {
					budget.release(1, charge);
				}
			}
		}
	}

	pub fn clear(&mut self) {
		self.slots.clear();
		self.release_charge(self.objects, self.bytes);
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

impl Drop for ObjectStore {
	fn drop(&mut self) {
		self.clear();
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

	#[test]
	fn temporary_invocation_storage_shares_and_releases_application_budget() {
		let mut live = ObjectStore::new(2, 8);
		live.allocate(1, 1, 5).unwrap();
		{
			let mut temporary = live.temporary_store();
			assert_eq!(
				temporary.allocate(2, 1, 4),
				Err(ObjectStoreError::ByteLimit)
			);
			temporary.allocate(2, 1, 3).unwrap();
			assert_eq!((live.objects(), live.bytes()), (2, 8));
		}
		assert_eq!((live.objects(), live.bytes()), (1, 5));
	}
}
