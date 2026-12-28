use alloc::vec::Vec;

use crate::{
	ScalarType,
	memory::{ObjectHandle, ObjectStore, ObjectStoreError, OwnedObject, PackedList},
};

/// Owns the packed allocations in a queued event, separately from its inline words.
#[derive(Debug)]
pub struct OwnedEventPayload {
	words: Vec<u64>,
	objects: Vec<(usize, Option<OwnedObject>)>,
}

impl OwnedEventPayload {
	fn validate(
		store: &ObjectStore,
		owner: u64,
		layout: &[u8],
		words: &[u64],
	) -> Result<usize, ObjectStoreError> {
		if layout.len() != words.len() {
			return Err(ObjectStoreError::WrongLayout);
		}

		let mut count = 0;
		for (index, (&raw, &bits)) in layout.iter().zip(words).enumerate() {
			let kind = ScalarType::try_from(raw).map_err(|_| ObjectStoreError::WrongLayout)?;
			if !kind.valid_bits(bits) {
				return Err(ObjectStoreError::WrongLayout);
			}

			if !kind.is_owned_handle_slot() || bits == 0 {
				continue;
			}

			if layout[..index]
				.iter()
				.zip(&words[..index])
				.any(|(&other, &previous)| {
					ScalarType::try_from(other).is_ok_and(ScalarType::is_owned_handle_slot)
						&& previous == bits
				}) {
				return Err(ObjectStoreError::InvalidHandle);
			}

			PackedList::validate_detachable(store, ObjectHandle::from_bits(bits), owner)?;
			count += 1;
		}

		Ok(count)
	}

	pub(crate) fn capture(
		store: &mut ObjectStore,
		owner: u64,
		layout: &[u8],
		words: &[u64],
	) -> Result<Self, ObjectStoreError> {
		let count = Self::validate(store, owner, layout, words)?;
		let mut payload = Self {
			words: Vec::new(),
			objects: Vec::new(),
		};
		payload
			.words
			.try_reserve_exact(words.len())
			.map_err(|_| ObjectStoreError::OutOfMemory)?;
		payload
			.objects
			.try_reserve_exact(count)
			.map_err(|_| ObjectStoreError::OutOfMemory)?;
		payload.words.extend_from_slice(words);

		for (index, (&raw, &bits)) in layout.iter().zip(words).enumerate() {
			if ScalarType::try_from(raw).is_ok_and(ScalarType::is_owned_handle_slot) && bits != 0 {
				let object = PackedList::detach_owned(store, ObjectHandle::from_bits(bits), owner)?;
				payload.objects.push((index, Some(object)));
				payload.words[index] = 0;
			}
		}

		Ok(payload)
	}

	pub(crate) fn discard(
		store: &mut ObjectStore,
		owner: u64,
		layout: &[u8],
		words: &[u64],
	) -> Result<(), ObjectStoreError> {
		Self::validate(store, owner, layout, words)?;
		for (&raw, &bits) in layout.iter().zip(words) {
			if ScalarType::try_from(raw).is_ok_and(ScalarType::is_owned_handle_slot) && bits != 0 {
				PackedList::discard_owned(store, ObjectHandle::from_bits(bits), owner)?;
			}
		}

		Ok(())
	}

	pub(crate) fn attach(
		&mut self,
		store: &mut ObjectStore,
		owner: u64,
	) -> Result<(), ObjectStoreError> {
		for (index, slot) in &mut self.objects {
			let object = slot.take().ok_or(ObjectStoreError::InvalidHandle)?;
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
		for (index, slot) in &mut self.objects {
			let object = PackedList::detach_owned(
				store,
				ObjectHandle::from_bits(self.words[*index]),
				owner,
			)?;
			*slot = Some(object);
			self.words[*index] = 0;
		}

		Ok(())
	}

	pub(crate) fn contains_handle(&self, handle: ObjectHandle) -> bool {
		self.objects
			.iter()
			.any(|(index, _)| self.words[*index] == handle.bits())
	}

	pub(crate) fn words(&self) -> &[u64] {
		&self.words
	}
}
