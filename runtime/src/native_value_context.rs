use crate::{
	NativeBinding, NativeValueAccess, ScalarType,
	application::OwnedPayload,
	memory::{
		BORROW_OWNER, ObjectHandle, ObjectStore, ObjectStoreError, OwnedObject, PackedList,
		PackedString, TEMP_OWNER,
	},
	scheduler::PayloadAccess,
};

/// Scoped access to validated native arguments and results. No VM handles, component state,
/// scheduler, or unbudgeted allocations are exposed through this context.
pub struct NativeValueContext<'a> {
	store: &'a mut ObjectStore,
	borrowed: Option<(&'a OwnedPayload, PayloadAccess)>,
	binding: &'static NativeBinding,
	access: &'static [NativeValueAccess],
	arguments: &'a mut [u64],
	results: &'a mut [u64],
}

impl<'a> NativeValueContext<'a> {
	pub(crate) fn invoke(
		store: &'a mut ObjectStore,
		borrowed: Option<(&'a OwnedPayload, PayloadAccess)>,
		binding: &'static NativeBinding,
		arguments: &'a mut [u64],
		results: &'a mut [u64],
	) -> Result<(), &'static str> {
		let crate::NativeInvoke::Value(invoke, access) = binding.invoke else {
			return Err("invalid native value binding");
		};
		let mut context = Self {
			store,
			borrowed,
			binding,
			access,
			arguments,
			results,
		};
		context.validate_arguments()?;
		invoke(&mut context)?;
		context.finish()
	}

	fn owner(
		&self,
		handle: ObjectHandle,
		access: NativeValueAccess,
	) -> Result<u64, ObjectStoreError> {
		if let Some((payload, allowed)) = self.borrowed
			&& payload.contains_handle(handle)
		{
			if access == NativeValueAccess::Move
				|| (access == NativeValueAccess::Mutable && allowed == PayloadAccess::Read)
			{
				return Err(ObjectStoreError::WrongOwner);
			}

			return Ok(BORROW_OWNER);
		}

		Ok(TEMP_OWNER)
	}

	fn validate_arguments(&self) -> Result<(), &'static str> {
		for (index, ((&kind, &bits), &access)) in self
			.binding
			.parameters
			.iter()
			.zip(self.arguments.iter())
			.zip(self.access)
			.enumerate()
		{
			if !kind.valid_bits(bits) {
				return Err("invalid native argument");
			}
			if !kind.is_owned_handle_slot() || bits == 0 {
				continue;
			}
			if self.arguments[..index]
				.iter()
				.zip(&self.access[..index])
				.any(|(&previous, &mode)| {
					previous == bits
						&& mode != NativeValueAccess::Inline
						&& (access != NativeValueAccess::Read || mode != NativeValueAccess::Read)
				}) {
				return Err("aliased mutable or moved native argument");
			}
			let handle = ObjectHandle::from_bits(bits);
			let owner = self
				.owner(handle, access)
				.map_err(ObjectStoreError::message)?;
			if kind.is_string_handle() {
				PackedString::read(self.store, handle, owner).map_err(ObjectStoreError::message)?;
			} else {
				PackedList::validate_detachable(self.store, handle, owner)
					.map_err(ObjectStoreError::message)?;
			}
		}

		Ok(())
	}

	pub fn argument_word(&self, index: usize) -> Result<u64, &'static str> {
		if self.access.get(index) != Some(&NativeValueAccess::Inline) {
			return Err("invalid native scalar argument");
		}

		Ok(self.arguments[index])
	}

	fn object(
		&self,
		index: usize,
		string: bool,
		mutable: bool,
	) -> Result<Option<(ObjectHandle, u64)>, ObjectStoreError> {
		let kind = self
			.binding
			.parameters
			.get(index)
			.ok_or(ObjectStoreError::WrongLayout)?;
		let access = self.access[index];
		if !kind.is_owned_handle_slot()
			|| kind.is_string_handle() != string
			|| (mutable && !matches!(access, NativeValueAccess::Move | NativeValueAccess::Mutable))
		{
			return Err(ObjectStoreError::WrongLayout);
		}
		let bits = self.arguments[index];
		if bits == 0 {
			return if kind.is_optional_handle() {
				Ok(None)
			} else {
				Err(ObjectStoreError::InvalidHandle)
			};
		}
		let handle = ObjectHandle::from_bits(bits);

		Ok(Some((handle, self.owner(handle, access)?)))
	}

	pub fn string(&self, index: usize) -> Result<Option<&str>, ObjectStoreError> {
		self.object(index, true, false)?
			.map(|(handle, owner)| PackedString::read(self.store, handle, owner))
			.transpose()
	}

	pub fn bytes(&self, index: usize) -> Result<Option<&[u8]>, ObjectStoreError> {
		self.object(index, false, false)?
			.map(|(handle, owner)| PackedList::byte_values(self.store, handle, owner))
			.transpose()
	}

	/// Mutate only the values of a verified byte list through its exclusive native borrow.
	pub fn bytes_mut(&mut self, index: usize) -> Result<Option<&mut [u8]>, ObjectStoreError> {
		self.object(index, false, true)?
			.map(|(handle, owner)| PackedList::byte_values_mut(self.store, handle, owner))
			.transpose()
	}

	pub fn list_len(&self, index: usize, layout: &[ScalarType]) -> Result<usize, ObjectStoreError> {
		let (handle, owner) = self
			.object(index, false, false)?
			.ok_or(ObjectStoreError::InvalidHandle)?;
		PackedList::len(self.store, handle, owner, layout)
	}

	pub fn list_get(
		&self,
		index: usize,
		layout: &[ScalarType],
		element: usize,
		output: &mut [u64],
	) -> Result<(), ObjectStoreError> {
		let (handle, owner) = self
			.object(index, false, false)?
			.ok_or(ObjectStoreError::InvalidHandle)?;
		PackedList::get(self.store, handle, owner, layout, element, output)
	}

	pub fn append(
		&mut self,
		index: usize,
		layout: &[ScalarType],
		words: &[u64],
	) -> Result<(), ObjectStoreError> {
		let (handle, owner) = self
			.object(index, false, true)?
			.ok_or(ObjectStoreError::InvalidHandle)?;
		PackedList::append(self.store, handle, owner, layout, words)
	}

	pub fn append_bytes(
		&mut self,
		index: usize,
		segments: &[&[u8]],
	) -> Result<(), ObjectStoreError> {
		let (handle, owner) = self
			.object(index, false, true)?
			.ok_or(ObjectStoreError::InvalidHandle)?;
		PackedList::append_bytes(self.store, handle, owner, segments)
	}

	pub fn take_string(&mut self, index: usize) -> Result<Option<OwnedObject>, ObjectStoreError> {
		self.take(index, true)
	}

	pub fn take_list(&mut self, index: usize) -> Result<Option<OwnedObject>, ObjectStoreError> {
		self.take(index, false)
	}

	fn take(
		&mut self,
		index: usize,
		string: bool,
	) -> Result<Option<OwnedObject>, ObjectStoreError> {
		if self.access.get(index) != Some(&NativeValueAccess::Move) {
			return Err(ObjectStoreError::WrongOwner);
		}
		let Some((handle, owner)) = self.object(index, string, false)? else {
			return Ok(None);
		};
		let object = if string {
			PackedString::detach_owned(self.store, handle, owner)?
		} else {
			PackedList::detach_owned(self.store, handle, owner)?
		};
		self.arguments[index] = 0;

		Ok(Some(object))
	}

	pub fn allocate_string(&mut self, text: &str) -> Result<OwnedObject, ObjectStoreError> {
		PackedString::allocate_detached(&self.store.detached_allocator(), text)
	}

	pub fn allocate_list(
		&mut self,
		layout: &[ScalarType],
		length: usize,
	) -> Result<OwnedObject, ObjectStoreError> {
		PackedList::allocate_detached(&self.store.detached_allocator(), layout, length)
	}

	/// Copy a byte-list range into a separately budgeted owned buffer.
	pub fn copy_bytes(
		&mut self,
		index: usize,
		range: core::ops::Range<usize>,
	) -> Result<OwnedObject, ObjectStoreError> {
		let allocator = self.store.detached_allocator();
		let bytes = self
			.bytes(index)?
			.ok_or(ObjectStoreError::InvalidHandle)?
			.get(range)
			.ok_or(ObjectStoreError::Bounds)?;
		let mut result = PackedList::allocate_detached(&allocator, &[ScalarType::U8], bytes.len())?;
		PackedList::detached_u8_mut(&mut result)?.copy_from_slice(bytes);

		Ok(result)
	}

	/// Validate UTF-8 before copying a range into an immutable string.
	pub fn copy_utf8(
		&mut self,
		index: usize,
		range: core::ops::Range<usize>,
	) -> Result<OwnedObject, ObjectStoreError> {
		let allocator = self.store.detached_allocator();
		let bytes = self
			.bytes(index)?
			.ok_or(ObjectStoreError::InvalidHandle)?
			.get(range)
			.ok_or(ObjectStoreError::Bounds)?;
		let text = core::str::from_utf8(bytes).map_err(|_| ObjectStoreError::WrongLayout)?;
		PackedString::allocate_detached(&allocator, text)
	}

	pub fn set_result_word(&mut self, index: usize, bits: u64) -> Result<(), &'static str> {
		if self
			.binding
			.return_layout
			.get(index)
			.is_none_or(|ty| ty.is_owned_handle_slot() || !ty.valid_bits(bits))
		{
			return Err("invalid native result slot");
		}
		self.results[index] = bits;

		Ok(())
	}

	pub fn set_result_list(
		&mut self,
		index: usize,
		object: OwnedObject,
	) -> Result<(), &'static str> {
		PackedList::validate_detached(&object).map_err(ObjectStoreError::message)?;
		self.set_result_object(index, false, object)
	}

	pub fn set_result_string(
		&mut self,
		index: usize,
		object: OwnedObject,
	) -> Result<(), &'static str> {
		PackedString::detached(&object).map_err(ObjectStoreError::message)?;
		self.set_result_object(index, true, object)
	}

	fn set_result_object(
		&mut self,
		index: usize,
		string: bool,
		object: OwnedObject,
	) -> Result<(), &'static str> {
		if self
			.binding
			.return_layout
			.get(index)
			.is_none_or(|ty| !ty.is_owned_handle_slot() || ty.is_string_handle() != string)
			|| self.results[index] != 0
		{
			return Err("invalid owned native result slot");
		}
		let handle = self
			.store
			.attach(object, TEMP_OWNER)
			.map_err(|(error, _)| error.message())?;
		self.results[index] = handle.bits();

		Ok(())
	}

	fn finish(&mut self) -> Result<(), &'static str> {
		for index in 0..self.arguments.len() {
			if self.access[index] == NativeValueAccess::Move && self.arguments[index] != 0 {
				let kind = self.binding.parameters[index];
				let handle = ObjectHandle::from_bits(self.arguments[index]);
				if kind.is_string_handle() {
					PackedString::release(self.store, handle, TEMP_OWNER)
						.map_err(ObjectStoreError::message)?;
				} else {
					PackedList::discard_owned(self.store, handle, TEMP_OWNER)
						.map_err(ObjectStoreError::message)?;
				}
				self.arguments[index] = 0;
			}
		}
		if self
			.binding
			.return_layout
			.iter()
			.zip(self.results.iter())
			.any(|(&kind, &bits)| !kind.valid_bits(bits))
		{
			return Err("invalid native return value");
		}

		Ok(())
	}
}

#[cfg(test)]
mod tests {
	use super::*;
	use crate::NativeInvoke;

	fn noop(_: &mut NativeValueContext<'_>) -> Result<(), &'static str> {
		Ok(())
	}

	fn attempt_mutation(context: &mut NativeValueContext<'_>) -> Result<(), &'static str> {
		assert_eq!(
			context.append_bytes(0, &[b"x"]),
			Err(ObjectStoreError::WrongLayout)
		);
		assert!(context.take_list(0).is_err());
		assert!(matches!(
			context.bytes_mut(0),
			Err(ObjectStoreError::WrongLayout)
		));
		assert_eq!(context.bytes(0).unwrap().unwrap(), b"a");
		Ok(())
	}

	fn mutate(context: &mut NativeValueContext<'_>) -> Result<(), &'static str> {
		let bytes = context.bytes_mut(0).unwrap().unwrap();
		bytes[0] = b'b';
		Ok(())
	}

	fn round_trip(context: &mut NativeValueContext<'_>) -> Result<(), &'static str> {
		let object = context
			.take_list(0)
			.map_err(ObjectStoreError::message)?
			.unwrap();
		assert!(context.take_list(0).is_err());
		context.set_result_list(0, object)
	}

	const LIST: &[ScalarType] = &[ScalarType::ListHandle];
	static READ: NativeBinding = NativeBinding {
		name: "Read",
		parameters: LIST,
		return_layout: &[],
		contextual: false,
		effects: 8,
		invoke: NativeInvoke::Value(attempt_mutation, &[NativeValueAccess::Read]),
	};
	static ALIAS: NativeBinding = NativeBinding {
		name: "Alias",
		parameters: &[ScalarType::ListHandle, ScalarType::ListHandle],
		return_layout: &[],
		contextual: false,
		effects: 8,
		invoke: NativeInvoke::Value(noop, &[NativeValueAccess::Mutable, NativeValueAccess::Read]),
	};
	static MOVE: NativeBinding = NativeBinding {
		name: "Move",
		parameters: LIST,
		return_layout: LIST,
		contextual: false,
		effects: 8,
		invoke: NativeInvoke::Value(round_trip, &[NativeValueAccess::Move]),
	};
	static DROP: NativeBinding = NativeBinding {
		name: "Drop",
		parameters: LIST,
		return_layout: &[],
		contextual: false,
		effects: 8,
		invoke: NativeInvoke::Value(noop, &[NativeValueAccess::Move]),
	};
	static MUTABLE: NativeBinding = NativeBinding {
		name: "Mutable",
		parameters: LIST,
		return_layout: &[],
		contextual: false,
		effects: 8,
		invoke: NativeInvoke::Value(mutate, &[NativeValueAccess::Mutable]),
	};

	#[test]
	fn borrowed_arguments_keep_access_and_moves_return_fresh_handles_without_copying() {
		let mut store = ObjectStore::new(4, 32);
		let handle = PackedList::allocate(&mut store, TEMP_OWNER, &[ScalarType::U8]).unwrap();
		PackedList::append_bytes(&mut store, handle, TEMP_OWNER, &[b"a"]).unwrap();
		let location = PackedList::byte_values(&store, handle, TEMP_OWNER)
			.unwrap()
			.as_ptr();
		let mut arguments = [handle.bits()];
		NativeValueContext::invoke(&mut store, None, &READ, &mut arguments, &mut []).unwrap();
		assert_eq!(arguments[0], handle.bits());
		NativeValueContext::invoke(&mut store, None, &MUTABLE, &mut arguments, &mut []).unwrap();
		assert_eq!(
			PackedList::byte_values(&store, handle, TEMP_OWNER).unwrap(),
			b"b"
		);
		let mut alias = [handle.bits(), handle.bits()];
		assert!(NativeValueContext::invoke(&mut store, None, &ALIAS, &mut alias, &mut []).is_err());
		let mut result = [0];
		NativeValueContext::invoke(&mut store, None, &MOVE, &mut arguments, &mut result).unwrap();
		assert_eq!(arguments[0], 0);
		assert_ne!(result[0], handle.bits());
		assert!(PackedList::byte_values(&store, handle, TEMP_OWNER).is_err());
		let fresh = ObjectHandle::from_bits(result[0]);
		assert_eq!(
			PackedList::byte_values(&store, fresh, TEMP_OWNER)
				.unwrap()
				.as_ptr(),
			location
		);
		assert_eq!(store.objects(), 1);
		NativeValueContext::invoke(&mut store, None, &DROP, &mut result, &mut []).unwrap();
		assert_eq!(store.objects(), 0);
		assert_eq!(store.bytes(), 0);
	}

	#[test]
	fn native_value_context_cannot_upgrade_a_readonly_event_borrow() {
		let mut store = ObjectStore::new(4, 32);
		let handle = PackedList::allocate(&mut store, TEMP_OWNER, &[ScalarType::U8]).unwrap();
		PackedList::append_bytes(&mut store, handle, TEMP_OWNER, &[b"a"]).unwrap();
		let mut payload =
			OwnedPayload::capture_typed(&mut store, TEMP_OWNER, LIST, &[handle.bits()]).unwrap();
		payload.attach(&mut store, BORROW_OWNER).unwrap();
		let mut argument = [payload.words()[0]];
		assert!(
			NativeValueContext::invoke(
				&mut store,
				Some((&payload, PayloadAccess::Read)),
				&MUTABLE,
				&mut argument,
				&mut []
			)
			.is_err()
		);
		assert!(
			NativeValueContext::invoke(
				&mut store,
				Some((&payload, PayloadAccess::Read)),
				&DROP,
				&mut argument,
				&mut []
			)
			.is_err()
		);
		NativeValueContext::invoke(
			&mut store,
			Some((&payload, PayloadAccess::Read)),
			&READ,
			&mut argument,
			&mut [],
		)
		.unwrap();
		payload.detach(&mut store, BORROW_OWNER).unwrap();
		drop(payload);
		assert_eq!(store.objects(), 0);
	}
}
