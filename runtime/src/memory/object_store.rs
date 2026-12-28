use alloc::vec::Vec;

use super::{ObjectHandle, ObjectStoreError, object_entry::ObjectEntry};

/// Bounded storage for application-owned packed objects. Handles never expose pointers.
pub struct ObjectStore {
	slots: Vec<Option<ObjectEntry>>,
	object_limit: usize,
	byte_limit: usize,
	objects: usize,
	bytes: usize,
}

impl ObjectStore {
	pub fn new(object_limit: usize, byte_limit: usize) -> Self {
		Self {
			slots: Vec::new(),
			object_limit,
			byte_limit,
			objects: 0,
			bytes: 0,
		}
	}

	pub fn objects(&self) -> usize {
		self.objects
	}

	/// Allocated payload capacity; slot metadata is separately bounded by object_limit.
	pub fn bytes(&self) -> usize {
		self.bytes
	}

	pub fn allocate(
		&mut self,
		owner: u64,
		layout: u32,
		size: usize,
	) -> Result<ObjectHandle, ObjectStoreError> {
		if self.objects >= self.object_limit {
			return Err(ObjectStoreError::ObjectLimit);
		}
		if size > self.byte_limit - self.bytes {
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
		bytes
			.try_reserve_exact(size)
			.map_err(|_| ObjectStoreError::OutOfMemory)?;
		if bytes.capacity() > self.byte_limit - self.bytes {
			return Err(ObjectStoreError::ByteLimit);
		}

		bytes.resize(size, 0);
		let handle = ObjectHandle::allocate(index)?;
		self.bytes += bytes.capacity();
		self.objects += 1;
		let entry = Some(ObjectEntry {
			handle,
			owner,
			layout,
			bytes,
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

	pub fn resize(
		&mut self,
		handle: ObjectHandle,
		owner: u64,
		layout: u32,
		size: usize,
	) -> Result<(), ObjectStoreError> {
		let entry = self.entry(handle, owner, layout)?;
		let old_capacity = entry.bytes.capacity();
		if size <= old_capacity {
			self.slots[handle.index()]
				.as_mut()
				.expect("checked handle")
				.bytes
				.resize(size, 0);

			return Ok(());
		}

		let available = self.byte_limit - (self.bytes - old_capacity);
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
		self.slots[handle.index()]
			.as_mut()
			.expect("checked handle")
			.bytes = bytes;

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
		self.bytes -= entry.bytes.capacity();
		Ok(entry.bytes)
	}

	pub fn release_owner(&mut self, owner: u64) {
		for slot in &mut self.slots {
			if slot.as_ref().is_some_and(|entry| entry.owner == owner) {
				let entry = slot.take().expect("matching owner");
				self.objects -= 1;
				self.bytes -= entry.bytes.capacity();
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
