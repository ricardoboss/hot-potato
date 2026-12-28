use alloc::vec::Vec;
use core::ops::Range;

use super::packed_layout::PackedLayout;
use crate::ScalarType;

#[derive(Debug)]
pub(super) struct PackedLayoutMetadata {
	offsets: Range<usize>,
	stride: usize,
	pub(super) byte_count: usize,
}

impl PackedLayoutMetadata {
	pub(super) fn build(types: &[u8], offsets: &mut Vec<u32>) -> Result<Self, &'static str> {
		let mut byte_count = 0usize;
		let mut stride = 0;
		let mut uniform = true;
		for (index, &ty) in types.iter().enumerate() {
			let width = ScalarType::try_from(ty)?.storage_width();
			if width == 0 {
				return Err("invalid slot type");
			}
			if index == 0 {
				stride = width;
			} else if width != stride {
				uniform = false;
			}
			byte_count = byte_count
				.checked_add(width)
				.ok_or("invalid storage layout")?;
		}
		let start = offsets.len();
		if !uniform {
			stride = 0;
			offsets
				.try_reserve_exact(types.len())
				.map_err(|_| "out of memory")?;
			let mut offset = 0usize;
			for &ty in types {
				offsets.push(u32::try_from(offset).map_err(|_| "invalid storage layout")?);
				offset += ScalarType::try_from(ty)?.storage_width();
			}
		}

		Ok(Self {
			offsets: start..offsets.len(),
			stride,
			byte_count,
		})
	}

	pub(super) fn view<'a>(&self, types: &'a [u8], offsets: &'a [u32]) -> PackedLayout<'a> {
		PackedLayout {
			types,
			offsets: &offsets[self.offsets.clone()],
			stride: self.stride,
			byte_count: self.byte_count,
		}
	}
}
