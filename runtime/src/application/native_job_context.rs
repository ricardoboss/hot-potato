use crate::{
	ScalarType,
	memory::{ObjectStoreError, OwnedObject, OwnedObjectAllocator, PackedList},
};

use super::OwnedPayload;

/// Worker-only access to the request, result, and bounded detached allocator.
/// No live VM handles or component state are accessible.
pub struct NativeJobContext<'a> {
	pub(super) request: &'a mut OwnedPayload,
	pub(super) result: &'a mut OwnedPayload,
	pub(super) request_layout: &'static [ScalarType],
	pub(super) result_layout: &'static [ScalarType],
	pub(super) allocator: &'a OwnedObjectAllocator,
}

impl NativeJobContext<'_> {
	pub fn argument_word(&self, index: usize) -> Result<u64, &'static str> {
		if self
			.request_layout
			.get(index)
			.is_none_or(|ty| ty.is_owned_handle_slot())
		{
			return Err("invalid job argument slot");
		}

		Ok(self.request.words()[index])
	}

	pub fn take_list(&mut self, index: usize) -> Result<Option<OwnedObject>, &'static str> {
		let kind = self
			.request_layout
			.get(index)
			.ok_or("invalid job argument slot")?;
		if !kind.is_owned_handle_slot() {
			return Err("job argument is not an owned list");
		}

		let object = self.request.take_object(index);
		if object.is_none() && *kind == ScalarType::ListHandle {
			return Err("missing owned job argument");
		}

		Ok(object)
	}

	pub fn allocate_list(
		&self,
		layout: &[ScalarType],
		length: usize,
	) -> Result<OwnedObject, ObjectStoreError> {
		PackedList::allocate_detached(self.allocator, layout, length)
	}

	pub fn set_result_word(&mut self, index: usize, bits: u64) -> Result<(), &'static str> {
		if self
			.result_layout
			.get(index)
			.is_none_or(|ty| ty.is_owned_handle_slot() || !ty.valid_bits(bits))
		{
			return Err("invalid job result slot");
		}

		self.result.words_mut()[index] = bits;
		Ok(())
	}

	pub fn set_result_list(
		&mut self,
		index: usize,
		object: OwnedObject,
	) -> Result<(), &'static str> {
		if self
			.result_layout
			.get(index)
			.is_none_or(|ty| !ty.is_owned_handle_slot())
			|| !self.allocator.owns(&object)
		{
			return Err("invalid owned job result slot");
		}

		PackedList::validate_detached(&object).map_err(ObjectStoreError::message)?;
		self.result
			.set_object(index, object)
			.map_err(ObjectStoreError::message)
	}
}
