use alloc::vec::Vec;

use crate::{
	ScalarType,
	memory::{ObjectHandle, ObjectStore, ObjectStoreError, OwnedObject, PackedList, PackedString},
};

/// Owns detached allocations and inline words while a payload is queued or running.
#[derive(Debug)]
pub struct OwnedPayload {
	words: Vec<u64>,
	objects: Vec<(usize, ScalarType, Option<OwnedObject>)>,
}

impl OwnedPayload {
	pub(super) fn inline(words: Vec<u64>) -> Self {
		Self {
			words,
			objects: Vec::new(),
		}
	}

	pub(super) fn result(layout: &[ScalarType]) -> Result<Self, ObjectStoreError> {
		let mut words = Vec::new();
		let mut objects = Vec::new();
		words
			.try_reserve_exact(layout.len())
			.map_err(|_| ObjectStoreError::OutOfMemory)?;
		objects
			.try_reserve_exact(layout.iter().filter(|ty| ty.is_owned_handle_slot()).count())
			.map_err(|_| ObjectStoreError::OutOfMemory)?;
		words.resize(layout.len(), 0);
		Ok(Self { words, objects })
	}

	fn validate(
		store: &ObjectStore,
		owner: u64,
		length: usize,
		kind_at: impl Fn(usize) -> Result<ScalarType, ObjectStoreError>,
		words: &[u64],
	) -> Result<usize, ObjectStoreError> {
		if length != words.len() {
			return Err(ObjectStoreError::WrongLayout);
		}

		let mut count = 0;
		for (index, &bits) in words.iter().enumerate() {
			let kind = kind_at(index)?;
			if !kind.valid_bits(bits) {
				return Err(ObjectStoreError::WrongLayout);
			}

			if !kind.is_owned_handle_slot() || bits == 0 {
				continue;
			}

			if words[..index].iter().enumerate().any(|(i, &previous)| {
				kind_at(i).is_ok_and(ScalarType::is_owned_handle_slot) && previous == bits
			}) {
				return Err(ObjectStoreError::InvalidHandle);
			}

			if kind.is_string_handle() {
				PackedString::read(store, ObjectHandle::from_bits(bits), owner)?;
			} else {
				PackedList::validate_detachable(store, ObjectHandle::from_bits(bits), owner)?;
			}
			count += 1;
		}

		Ok(count)
	}

	fn capture_with(
		store: &mut ObjectStore,
		owner: u64,
		length: usize,
		kind_at: impl Fn(usize) -> Result<ScalarType, ObjectStoreError>,
		words: &[u64],
	) -> Result<Self, ObjectStoreError> {
		let count = Self::validate(store, owner, length, &kind_at, words)?;
		let mut payload = Self::inline(Vec::new());
		payload
			.words
			.try_reserve_exact(words.len())
			.map_err(|_| ObjectStoreError::OutOfMemory)?;
		payload
			.objects
			.try_reserve_exact(count)
			.map_err(|_| ObjectStoreError::OutOfMemory)?;
		payload.words.extend_from_slice(words);

		for (index, &bits) in words.iter().enumerate() {
			let kind = kind_at(index)?;
			if kind.is_owned_handle_slot() && bits != 0 {
				let object = Self::detach_value(store, ObjectHandle::from_bits(bits), owner, kind)?;
				payload.objects.push((index, kind, Some(object)));
				payload.words[index] = 0;
			}
		}

		Ok(payload)
	}

	pub(crate) fn capture(
		store: &mut ObjectStore,
		owner: u64,
		layout: &[u8],
		words: &[u64],
	) -> Result<Self, ObjectStoreError> {
		Self::capture_with(
			store,
			owner,
			layout.len(),
			|index| ScalarType::try_from(layout[index]).map_err(|_| ObjectStoreError::WrongLayout),
			words,
		)
	}

	pub(crate) fn capture_typed(
		store: &mut ObjectStore,
		owner: u64,
		layout: &[ScalarType],
		words: &[u64],
	) -> Result<Self, ObjectStoreError> {
		Self::capture_with(store, owner, layout.len(), |index| Ok(layout[index]), words)
	}

	pub(crate) fn discard(
		store: &mut ObjectStore,
		owner: u64,
		layout: &[u8],
		words: &[u64],
	) -> Result<(), ObjectStoreError> {
		Self::validate(
			store,
			owner,
			layout.len(),
			|index| ScalarType::try_from(layout[index]).map_err(|_| ObjectStoreError::WrongLayout),
			words,
		)?;
		for (&raw, &bits) in layout.iter().zip(words) {
			let kind = ScalarType::try_from(raw).map_err(|_| ObjectStoreError::WrongLayout)?;
			if kind.is_owned_handle_slot() && bits != 0 {
				if kind.is_string_handle() {
					PackedString::release(store, ObjectHandle::from_bits(bits), owner)?;
				} else {
					PackedList::discard_owned(store, ObjectHandle::from_bits(bits), owner)?;
				}
			}
		}

		Ok(())
	}

	pub(crate) fn attach(
		&mut self,
		store: &mut ObjectStore,
		owner: u64,
	) -> Result<(), ObjectStoreError> {
		for (index, kind, slot) in &mut self.objects {
			let object = slot.take().ok_or(ObjectStoreError::InvalidHandle)?;
			Self::validate_detached(*kind, &object)?;
			match store.attach(object, owner) {
				Ok(handle) => self.words[*index] = handle.bits(),
				Err((error, object)) => {
					*slot = Some(object);
					return Err(error);
				},
			}
		}

		Ok(())
	}

	pub(crate) fn detach(
		&mut self,
		store: &mut ObjectStore,
		owner: u64,
	) -> Result<(), ObjectStoreError> {
		for (index, kind, slot) in &mut self.objects {
			let object = Self::detach_value(
				store,
				ObjectHandle::from_bits(self.words[*index]),
				owner,
				*kind,
			)?;
			*slot = Some(object);
			self.words[*index] = 0;
		}

		Ok(())
	}

	pub(crate) fn contains_handle(&self, handle: ObjectHandle) -> bool {
		self.objects
			.iter()
			.any(|(index, _, _)| self.words[*index] == handle.bits())
	}

	pub(super) fn take_object(&mut self, index: usize) -> Option<OwnedObject> {
		self.objects
			.iter_mut()
			.find(|(slot, _, _)| *slot == index)
			.and_then(|(_, _, value)| value.take())
	}

	pub(super) fn set_object(
		&mut self,
		index: usize,
		kind: ScalarType,
		object: OwnedObject,
	) -> Result<(), ObjectStoreError> {
		if self.objects.iter().any(|(slot, _, _)| *slot == index) {
			return Err(ObjectStoreError::InvalidHandle);
		}

		self.objects.push((index, kind, Some(object)));
		Ok(())
	}

	pub(super) fn validate_result(&self, layout: &[ScalarType]) -> Result<(), &'static str> {
		for (index, (&kind, &bits)) in layout.iter().zip(&self.words).enumerate() {
			if kind.is_owned_handle_slot() {
				let object = self
					.objects
					.iter()
					.find(|(slot, _, _)| *slot == index)
					.and_then(|(_, _, value)| value.as_ref());
				if let Some(object) = object {
					Self::validate_detached(kind, object).map_err(ObjectStoreError::message)?;
				} else if !kind.is_optional_handle() {
					return Err("missing owned job result");
				}
			} else if !kind.valid_bits(bits) {
				return Err("invalid native job return value");
			}
		}

		Ok(())
	}

	fn detach_value(
		store: &mut ObjectStore,
		handle: ObjectHandle,
		owner: u64,
		kind: ScalarType,
	) -> Result<OwnedObject, ObjectStoreError> {
		if kind.is_string_handle() {
			PackedString::detach_owned(store, handle, owner)
		} else {
			PackedList::detach_owned(store, handle, owner)
		}
	}

	pub(super) fn validate_detached(
		kind: ScalarType,
		object: &OwnedObject,
	) -> Result<(), ObjectStoreError> {
		if kind.is_string_handle() {
			PackedString::detached(object).map(|_| ())
		} else {
			PackedList::validate_detached(object)
		}
	}

	pub(crate) fn words(&self) -> &[u64] {
		&self.words
	}

	pub(super) fn words_mut(&mut self) -> &mut [u64] {
		&mut self.words
	}

	pub(super) fn into_words(self) -> Vec<u64> {
		self.words
	}
}
