use hotpotato_vm::memory::{ObjectHandle, ObjectStore, ObjectStoreError};

#[test]
fn checked_handles_cannot_alias_reallocated_or_other_store_objects() {
	let mut store = ObjectStore::new(1, 4);
	let first = store.allocate(1, 10, 4).unwrap();
	assert_eq!(ObjectHandle::from_bits(first.bits()), first);
	store.release(first, 1, 10).unwrap();
	let second = store.allocate(1, 10, 4).unwrap();
	assert_ne!(first, second);
	assert_eq!(
		store.read(first, 1, 10),
		Err(ObjectStoreError::InvalidHandle)
	);
	let mut other = ObjectStore::new(1, 4);
	let third = other.allocate(1, 10, 4).unwrap();
	assert_eq!(
		store.read(third, 1, 10),
		Err(ObjectStoreError::InvalidHandle)
	);
	store.clear();
	let fourth = store.allocate(1, 10, 4).unwrap();
	assert_ne!(second, fourth);
	assert_eq!(
		store.read(second, 1, 10),
		Err(ObjectStoreError::InvalidHandle)
	);
}

#[test]
fn rejects_limits_without_mutating_existing_allocations() {
	let mut store = ObjectStore::new(2, 4);
	let first = store.allocate(1, 10, 3).unwrap();
	store
		.write(first, 1, 10)
		.unwrap()
		.copy_from_slice(&[1, 2, 3]);
	assert_eq!(store.allocate(1, 10, 2), Err(ObjectStoreError::ByteLimit));
	let second = store.allocate(2, 20, 1).unwrap();
	assert_eq!(store.allocate(1, 10, 0), Err(ObjectStoreError::ObjectLimit));
	assert_eq!(store.read(first, 1, 10).unwrap(), [1, 2, 3]);
	assert_eq!(store.bytes(), 4);
	store.release(second, 2, 20).unwrap();
	assert_eq!(store.bytes(), 3);
	assert_eq!(store.objects(), 1);
}

#[test]
fn move_changes_owner_and_cleanup_leaves_unrelated_objects() {
	let mut store = ObjectStore::new(3, 10);
	let first = store.allocate(1, 10, 2).unwrap();
	let second = store.allocate(1, 10, 3).unwrap();
	let third = store.allocate(2, 20, 4).unwrap();
	store.write(first, 1, 10).unwrap().copy_from_slice(&[7, 9]);
	assert_eq!(store.read(first, 2, 10), Err(ObjectStoreError::WrongOwner));
	assert_eq!(store.read(first, 1, 20), Err(ObjectStoreError::WrongLayout));
	store.transfer(first, 1, 10, 2).unwrap();
	assert_eq!(store.write(first, 1, 10), Err(ObjectStoreError::WrongOwner));
	store.release_owner(1);
	assert_eq!(
		store.read(second, 1, 10),
		Err(ObjectStoreError::InvalidHandle)
	);
	assert_eq!(store.read(first, 2, 10).unwrap(), [7, 9]);
	assert_eq!(store.read(third, 2, 20).unwrap(), [0; 4]);
	assert_eq!(store.objects(), 2);
	store.release_owner(2);
	assert_eq!(store.objects(), 0);
	assert_eq!(store.bytes(), 0);
}

#[test]
fn detached_allocations_move_without_copying_and_keep_the_same_budget() {
	let mut store = ObjectStore::new(1, 4);
	let handle = store.allocate(1, 10, 4).unwrap();
	store
		.write(handle, 1, 10)
		.unwrap()
		.copy_from_slice(&[1, 2, 3, 4]);
	let address = store.read(handle, 1, 10).unwrap().as_ptr() as usize;
	let object = store.detach(handle, 1, 10).unwrap();
	assert_eq!(object.layout(), 10);
	assert_eq!(object.bytes().as_ptr() as usize, address);
	assert_eq!((store.objects(), store.bytes()), (1, 4));
	assert_eq!(
		store.read(handle, 1, 10),
		Err(ObjectStoreError::InvalidHandle)
	);
	assert_eq!(store.allocate(2, 10, 0), Err(ObjectStoreError::ObjectLimit));

	let object = std::thread::spawn(move || {
		let mut object = object;
		object.bytes_mut()[0] = 9;
		object
	})
	.join()
	.unwrap();
	let mut other = ObjectStore::new(1, 4);
	let (error, object) = other.attach(object, 2).unwrap_err();
	assert_eq!(error, ObjectStoreError::WrongOwner);
	let returned = store.attach(object, 2).unwrap();
	assert_ne!(handle, returned);
	assert_eq!(
		store.read(returned, 2, 10).unwrap().as_ptr() as usize,
		address
	);
	assert_eq!(store.read(returned, 2, 10).unwrap(), [9, 2, 3, 4]);
	assert_eq!((store.objects(), store.bytes()), (1, 4));
	store.release(returned, 2, 10).unwrap();
	assert_eq!((store.objects(), store.bytes()), (0, 0));
}

#[test]
fn canceled_worker_keeps_detached_charge_across_application_clear_until_drop() {
	let mut store = ObjectStore::new(2, 8);
	let handle = store.allocate(1, 10, 6).unwrap();
	let object = store.detach(handle, 1, 10).unwrap();
	let local = store.allocate(2, 20, 2).unwrap();
	assert_eq!(
		store.resize(local, 2, 20, 3),
		Err(ObjectStoreError::ByteLimit)
	);
	store.clear();
	assert_eq!((store.objects(), store.bytes()), (1, 6));
	assert_eq!(store.allocate(3, 10, 3), Err(ObjectStoreError::ByteLimit));

	std::thread::spawn(move || drop(object)).join().unwrap();
	assert_eq!((store.objects(), store.bytes()), (0, 0));
	let replacement = store.allocate(3, 10, 8).unwrap();
	assert_eq!(store.read(replacement, 3, 10).unwrap().len(), 8);
}
#[test]
fn worker_result_allocations_share_live_limits_and_survive_clear() {
	let mut store = ObjectStore::new(3, 10);
	let handle = store.allocate(1, 10, 4).unwrap();
	let allocator = store.detached_allocator();
	let result = std::thread::spawn(move || {
		let mut result = allocator.allocate(20, 6).unwrap();
		result.bytes_mut()[0] = 9;
		assert!(matches!(
			allocator.allocate(20, 1),
			Err(ObjectStoreError::ByteLimit)
		));
		result
	})
	.join()
	.unwrap();

	assert_eq!((store.objects(), store.bytes()), (2, 10));
	assert_eq!(
		store.resize(handle, 1, 10, 5),
		Err(ObjectStoreError::ByteLimit)
	);
	assert_eq!(store.allocate(2, 10, 1), Err(ObjectStoreError::ByteLimit));
	store.clear();
	assert_eq!((store.objects(), store.bytes()), (1, 6));

	let returned = store.attach(result, 2).unwrap();
	assert_eq!(store.read(returned, 2, 20).unwrap()[0], 9);
	assert_eq!((store.objects(), store.bytes()), (1, 6));
	store.release(returned, 2, 20).unwrap();
	assert_eq!((store.objects(), store.bytes()), (0, 0));
}

#[test]
fn concurrent_worker_and_vm_allocations_cannot_oversubscribe() {
	use std::sync::{Arc, Barrier};
	let mut store = ObjectStore::new(2, 8);
	let allocator = store.detached_allocator();
	for _ in 0..100 {
		let barrier = Arc::new(Barrier::new(2));
		let worker_barrier = Arc::clone(&barrier);
		let allocator = allocator.clone();
		let worker = std::thread::spawn(move || {
			worker_barrier.wait();
			allocator.allocate(10, 6)
		});
		barrier.wait();
		let local = store.allocate(1, 10, 6);
		let remote = worker.join().unwrap();
		assert_ne!(local.is_ok(), remote.is_ok());
		assert_eq!((store.objects(), store.bytes()), (1, 6));
		if let Ok(handle) = local {
			store.release(handle, 1, 10).unwrap();
		}
		drop(remote);
		assert_eq!((store.objects(), store.bytes()), (0, 0));
	}
}

#[test]
fn immutable_strings_charge_utf8_bytes_and_cannot_alias_lists() {
	use hotpotato_vm::{
		ScalarType,
		memory::{PackedList, PackedString},
	};
	let mut store = ObjectStore::new(2, 8);
	let text = PackedString::allocate(&mut store, 1, "é").unwrap();
	let clone = PackedString::clone_value(&mut store, text, 1, 1).unwrap();
	assert_ne!(text, clone);
	assert_eq!(store.bytes(), 4);
	assert_eq!(PackedString::read(&store, clone, 1).unwrap(), "é");
	assert_eq!(
		PackedList::len(&store, text, 1, &[ScalarType::U8]),
		Err(ObjectStoreError::WrongLayout)
	);
	assert_eq!(
		PackedString::allocate(&mut store, 1, "x"),
		Err(ObjectStoreError::ObjectLimit)
	);
	PackedString::release(&mut store, clone, 1).unwrap();
	assert_eq!(
		PackedString::read(&store, clone, 1),
		Err(ObjectStoreError::InvalidHandle)
	);
	assert_eq!(store.bytes(), 2);
	let detached = store.detached_allocator();
	let value = PackedString::allocate_detached(&detached, "é").unwrap();
	assert_eq!(PackedString::detached(&value).unwrap(), "é");
	assert_eq!(store.bytes(), 4);
	drop(value);
	assert_eq!(store.bytes(), 2);
}
