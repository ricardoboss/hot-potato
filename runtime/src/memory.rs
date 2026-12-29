mod object_entry;
mod object_handle;
mod object_store;
mod object_store_error;
mod owned_object;
mod owned_object_allocator;
mod packed_list;
mod packed_string;
mod shared_budget;

pub use object_handle::ObjectHandle;
pub use object_store::ObjectStore;
pub use object_store_error::ObjectStoreError;
pub use owned_object::OwnedObject;
pub use owned_object_allocator::OwnedObjectAllocator;
pub use packed_list::PackedList;
pub use packed_string::PackedString;

pub(crate) const TEMP_OWNER: u64 = u64::MAX;
pub(crate) const BORROW_OWNER: u64 = u64::MAX - 1;
