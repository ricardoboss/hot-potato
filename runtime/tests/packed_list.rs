use hotpotato_vm::{
	ScalarType,
	memory::{ObjectStore, ObjectStoreError, PackedList},
};

#[test]
fn mixed_inline_list_uses_packed_storage_and_checks_layout_and_bounds() {
	let mut store = ObjectStore::new(1, 34);
	let layout = [ScalarType::U8, ScalarType::I16];
	let list = PackedList::allocate(&mut store, 1, &layout).unwrap();
	for value in 0..10u64 {
		PackedList::append(&mut store, list, 1, &layout, &[value, (-3i64) as u64]).unwrap();
	}
	assert_eq!(PackedList::len(&store, list, 1, &layout), Ok(10));
	assert_eq!(store.bytes(), 34);
	let mut value = [0; 2];
	PackedList::get(&store, list, 1, &layout, 9, &mut value).unwrap();
	assert_eq!(value, [9, (-3i64) as u64]);
	assert_eq!(
		PackedList::get(&store, list, 1, &layout, 10, &mut value),
		Err(ObjectStoreError::Bounds)
	);
	assert_eq!(
		PackedList::len(&store, list, 1, &[ScalarType::I8, ScalarType::U16]),
		Err(ObjectStoreError::WrongLayout)
	);
	assert_eq!(
		PackedList::len(&store, list, 2, &layout),
		Err(ObjectStoreError::WrongOwner)
	);
}

#[test]
fn list_growth_rejects_bad_values_and_budget_overflow_without_losing_elements() {
	let mut store = ObjectStore::new(1, 6);
	let layout = [ScalarType::Bool];
	let list = PackedList::allocate(&mut store, 1, &layout).unwrap();
	assert_eq!(
		PackedList::append(&mut store, list, 1, &layout, &[2]),
		Err(ObjectStoreError::WrongLayout)
	);
	for value in [1, 0, 1] {
		PackedList::append(&mut store, list, 1, &layout, &[value]).unwrap();
	}
	assert_eq!(
		PackedList::append(&mut store, list, 1, &layout, &[0]),
		Err(ObjectStoreError::ByteLimit)
	);
	assert_eq!(PackedList::len(&store, list, 1, &layout), Ok(3));
	let mut value = [0];
	PackedList::get(&store, list, 1, &layout, 2, &mut value).unwrap();
	assert_eq!(value, [1]);
	PackedList::release(&mut store, list, 1, &layout).unwrap();
	assert_eq!(store.bytes(), 0);
}

#[test]
fn detached_byte_buffer_truncation_retains_capacity_charge_and_bounds() {
	let mut store = ObjectStore::new(1, 11);
	let allocator = store.detached_allocator();
	let mut buffer = PackedList::allocate_detached(&allocator, &[ScalarType::U8], 8).unwrap();
	PackedList::detached_u8_mut(&mut buffer).unwrap()[..3].copy_from_slice(b"abc");
	assert_eq!(PackedList::truncate_detached_u8(&mut buffer, 3), Ok(()));
	assert_eq!(PackedList::detached_u8(&buffer).unwrap(), b"abc");
	assert_eq!(
		PackedList::truncate_detached_u8(&mut buffer, 4),
		Err(ObjectStoreError::Bounds)
	);
	assert_eq!(store.bytes(), 11);
	drop(buffer);
	assert_eq!(store.bytes(), 0);
}
