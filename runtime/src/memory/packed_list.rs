use crate::ScalarType;

use super::{ObjectHandle, ObjectStore, ObjectStoreError, OwnedObject};

const LIST_LAYOUT: u32 = u32::MAX;

/// Checked owned sequence of inline packed values. No integer-word expansion in storage.
pub struct PackedList;

impl PackedList {
	pub fn allocate(
		store: &mut ObjectStore,
		owner: u64,
		layout: &[ScalarType],
	) -> Result<ObjectHandle, ObjectStoreError> {
		Self::width(layout)?;
		let words = u16::try_from(layout.len()).map_err(|_| ObjectStoreError::WrongLayout)?;
		let header = 2 + layout.len();
		let handle = store.allocate(owner, LIST_LAYOUT, header)?;
		let bytes = store.write(handle, owner, LIST_LAYOUT)?;
		bytes[..2].copy_from_slice(&words.to_le_bytes());
		for (target, &kind) in bytes[2..].iter_mut().zip(layout) {
			*target = kind as u8;
		}

		Ok(handle)
	}

	pub fn len(
		store: &ObjectStore,
		handle: ObjectHandle,
		owner: u64,
		layout: &[ScalarType],
	) -> Result<usize, ObjectStoreError> {
		let (values, width) = Self::values(store, handle, owner, layout)?;

		Ok(values.len() / width)
	}

	pub fn append(
		store: &mut ObjectStore,
		handle: ObjectHandle,
		owner: u64,
		layout: &[ScalarType],
		words: &[u64],
	) -> Result<(), ObjectStoreError> {
		let (values, width) = Self::values(store, handle, owner, layout)?;
		if layout.len() != words.len()
			|| layout
				.iter()
				.zip(words)
				.any(|(&kind, &bits)| !kind.valid_bits(bits))
		{
			return Err(ObjectStoreError::WrongLayout);
		}

		let offset = 2 + layout.len() + values.len();
		let end = offset
			.checked_add(width)
			.ok_or(ObjectStoreError::ByteLimit)?;
		store.resize(handle, owner, LIST_LAYOUT, end)?;
		let bytes = store.write(handle, owner, LIST_LAYOUT)?;
		let mut cursor = offset;
		for (&kind, &bits) in layout.iter().zip(words) {
			let next = cursor + kind.storage_width();
			kind.write_packed(&mut bytes[cursor..next], bits)
				.map_err(|_| ObjectStoreError::WrongLayout)?;
			cursor = next;
		}

		Ok(())
	}

	pub fn get(
		store: &ObjectStore,
		handle: ObjectHandle,
		owner: u64,
		layout: &[ScalarType],
		index: usize,
		words: &mut [u64],
	) -> Result<(), ObjectStoreError> {
		let (values, width) = Self::values(store, handle, owner, layout)?;

		if words.len() != layout.len() {
			return Err(ObjectStoreError::WrongLayout);
		}

		let offset = index.checked_mul(width).ok_or(ObjectStoreError::Bounds)?;
		let end = offset.checked_add(width).ok_or(ObjectStoreError::Bounds)?;
		let value = values.get(offset..end).ok_or(ObjectStoreError::Bounds)?;
		let mut cursor = 0;
		for (&kind, output) in layout.iter().zip(words) {
			let next = cursor + kind.storage_width();
			*output = kind
				.read_packed(&value[cursor..next])
				.map_err(|_| ObjectStoreError::WrongLayout)?;
			cursor = next;
		}

		Ok(())
	}

	pub fn release(
		store: &mut ObjectStore,
		handle: ObjectHandle,
		owner: u64,
		layout: &[ScalarType],
	) -> Result<(), ObjectStoreError> {
		Self::values(store, handle, owner, layout)?;
		store.release(handle, owner, LIST_LAYOUT)
	}

	pub(crate) fn validate_detachable(
		store: &ObjectStore,
		handle: ObjectHandle,
		owner: u64,
	) -> Result<(), ObjectStoreError> {
		let bytes = store.read(handle, owner, LIST_LAYOUT)?;
		let count = u16::from_le_bytes(
			bytes
				.get(..2)
				.ok_or(ObjectStoreError::WrongLayout)?
				.try_into()
				.map_err(|_| ObjectStoreError::WrongLayout)?,
		) as usize;
		let layout = bytes
			.get(2..2 + count)
			.ok_or(ObjectStoreError::WrongLayout)?;
		let mut width = 0usize;
		for &raw in layout {
			let kind = ScalarType::try_from(raw).map_err(|_| ObjectStoreError::WrongLayout)?;
			if !kind.is_integer() && kind != ScalarType::Bool {
				return Err(ObjectStoreError::WrongLayout);
			}

			width = width
				.checked_add(kind.storage_width())
				.ok_or(ObjectStoreError::ByteLimit)?;
		}

		if width == 0 || !(bytes.len() - 2 - count).is_multiple_of(width) {
			return Err(ObjectStoreError::WrongLayout);
		}

		Ok(())
	}

	pub(crate) fn detach_owned(
		store: &mut ObjectStore,
		handle: ObjectHandle,
		owner: u64,
	) -> Result<OwnedObject, ObjectStoreError> {
		Self::validate_detachable(store, handle, owner)?;
		store.detach(handle, owner, LIST_LAYOUT)
	}

	pub(crate) fn discard_owned(
		store: &mut ObjectStore,
		handle: ObjectHandle,
		owner: u64,
	) -> Result<(), ObjectStoreError> {
		Self::validate_detachable(store, handle, owner)?;
		store.release(handle, owner, LIST_LAYOUT)
	}

	fn width(layout: &[ScalarType]) -> Result<usize, ObjectStoreError> {
		if layout.is_empty()
			|| layout.iter().any(|kind| {
				!kind.is_integer()
					&& !matches!(kind, ScalarType::Bool | ScalarType::ComponentDescription)
			}) {
			return Err(ObjectStoreError::WrongLayout);
		}

		layout
			.iter()
			.try_fold(0usize, |width, kind| {
				width.checked_add(kind.storage_width())
			})
			.ok_or(ObjectStoreError::ByteLimit)
	}

	fn values<'a>(
		store: &'a ObjectStore,
		handle: ObjectHandle,
		owner: u64,
		layout: &[ScalarType],
	) -> Result<(&'a [u8], usize), ObjectStoreError> {
		let width = Self::width(layout)?;
		let bytes = store.read(handle, owner, LIST_LAYOUT)?;
		let count = bytes.get(..2).ok_or(ObjectStoreError::WrongLayout)?;
		if usize::from(u16::from_le_bytes(
			count
				.try_into()
				.map_err(|_| ObjectStoreError::WrongLayout)?,
		)) != layout.len()
		{
			return Err(ObjectStoreError::WrongLayout);
		}

		let header = 2 + layout.len();
		let stored = bytes.get(2..header).ok_or(ObjectStoreError::WrongLayout)?;
		if stored
			.iter()
			.zip(layout)
			.any(|(&actual, &expected)| actual != expected as u8)
		{
			return Err(ObjectStoreError::WrongLayout);
		}

		let values = &bytes[header..];
		if values.len() % width != 0 {
			return Err(ObjectStoreError::WrongLayout);
		}

		Ok((values, width))
	}
}
