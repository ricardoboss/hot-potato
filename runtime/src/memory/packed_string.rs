use super::{ObjectHandle, ObjectStore, ObjectStoreError, OwnedObject, OwnedObjectAllocator};

const STRING_LAYOUT: u32 = u32::MAX - 3;

/// An owned, immutable UTF-8 string in the bounded object store.
pub struct PackedString;

impl PackedString {
	pub fn allocate(
		store: &mut ObjectStore,
		owner: u64,
		text: &str,
	) -> Result<ObjectHandle, ObjectStoreError> {
		let handle = store.allocate(owner, STRING_LAYOUT, text.len())?;
		store
			.write(handle, owner, STRING_LAYOUT)?
			.copy_from_slice(text.as_bytes());
		Ok(handle)
	}

	pub fn read(
		store: &ObjectStore,
		handle: ObjectHandle,
		owner: u64,
	) -> Result<&str, ObjectStoreError> {
		core::str::from_utf8(store.read(handle, owner, STRING_LAYOUT)?)
			.map_err(|_| ObjectStoreError::WrongLayout)
	}

	pub fn byte_length(
		store: &ObjectStore,
		handle: ObjectHandle,
		owner: u64,
	) -> Result<usize, ObjectStoreError> {
		Ok(store.read(handle, owner, STRING_LAYOUT)?.len())
	}

	pub fn equals(
		store: &ObjectStore,
		left: ObjectHandle,
		left_owner: u64,
		right: ObjectHandle,
		right_owner: u64,
	) -> Result<bool, ObjectStoreError> {
		Ok(store.read(left, left_owner, STRING_LAYOUT)?
			== store.read(right, right_owner, STRING_LAYOUT)?)
	}

	pub fn clone_value(
		store: &mut ObjectStore,
		handle: ObjectHandle,
		owner: u64,
		new_owner: u64,
	) -> Result<ObjectHandle, ObjectStoreError> {
		Self::read(store, handle, owner)?;
		store.clone_allocation(handle, owner, STRING_LAYOUT, new_owner)
	}

	pub fn release(
		store: &mut ObjectStore,
		handle: ObjectHandle,
		owner: u64,
	) -> Result<(), ObjectStoreError> {
		store.release(handle, owner, STRING_LAYOUT)
	}

	pub fn allocate_detached(
		allocator: &OwnedObjectAllocator,
		text: &str,
	) -> Result<OwnedObject, ObjectStoreError> {
		let mut object = allocator.allocate(STRING_LAYOUT, text.len())?;
		object.bytes_mut().copy_from_slice(text.as_bytes());
		Ok(object)
	}

	pub fn detached(object: &OwnedObject) -> Result<&str, ObjectStoreError> {
		if object.layout() != STRING_LAYOUT {
			return Err(ObjectStoreError::WrongLayout);
		}
		core::str::from_utf8(object.bytes()).map_err(|_| ObjectStoreError::WrongLayout)
	}

	pub(crate) fn detach_owned(
		store: &mut ObjectStore,
		handle: ObjectHandle,
		owner: u64,
	) -> Result<OwnedObject, ObjectStoreError> {
		Self::read(store, handle, owner)?;
		store.detach(handle, owner, STRING_LAYOUT)
	}
}
