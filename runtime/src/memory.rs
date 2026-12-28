mod detached_budget;
mod object_entry;
mod object_handle;
mod object_store;
mod object_store_error;
mod owned_object;
mod packed_list;

pub use object_handle::ObjectHandle;
pub use object_store::ObjectStore;
pub use object_store_error::ObjectStoreError;
pub use owned_object::OwnedObject;
pub use packed_list::PackedList;

pub(crate) const TEMP_OWNER: u64 = u64::MAX;
pub(crate) const BORROW_OWNER: u64 = u64::MAX - 1;
