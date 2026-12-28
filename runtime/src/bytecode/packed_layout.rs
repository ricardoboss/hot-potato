use crate::ScalarType;

/// A verified byte layout for a sequence of typed slots.
#[derive(Clone, Copy, Debug)]
pub(super) struct PackedLayout<'a> {
	pub(super) types: &'a [u8],
	pub(super) offsets: &'a [u32],
	pub(super) stride: usize,
	pub(super) byte_count: usize,
}

impl PackedLayout<'_> {
	pub(super) fn len(self) -> usize {
		self.types.len()
	}

	pub(super) fn type_at(self, index: usize) -> Option<ScalarType> {
		self.types
			.get(index)
			.and_then(|&ty| ScalarType::try_from(ty).ok())
	}

	fn range(self, index: usize) -> Result<(ScalarType, core::ops::Range<usize>), &'static str> {
		let ty = self.type_at(index).ok_or("invalid slot index")?;
		let offset = if self.stride == 0 {
			*self.offsets.get(index).ok_or("invalid slot offset")? as usize
		} else {
			index * self.stride
		};

		Ok((ty, offset..offset + ty.storage_width()))
	}

	pub(super) fn read(self, storage: &[u8], index: usize) -> Result<u64, &'static str> {
		let (ty, range) = self.range(index)?;
		ty.read_packed(storage.get(range).ok_or("invalid slot storage")?)
	}

	pub(super) fn write(
		self,
		storage: &mut [u8],
		index: usize,
		bits: u64,
	) -> Result<(), &'static str> {
		let (ty, range) = self.range(index)?;
		ty.write_packed(storage.get_mut(range).ok_or("invalid slot storage")?, bits)
	}
}
