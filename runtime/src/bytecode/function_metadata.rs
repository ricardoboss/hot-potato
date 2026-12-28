use core::ops::Range;

use crate::NativeBinding;

use super::{Function, packed_layout_metadata::PackedLayoutMetadata};

#[derive(Debug)]
pub(super) struct FunctionMetadata {
	pub(super) name: Range<usize>,
	pub(super) returns: Range<usize>,
	pub(super) parameter_count: usize,
	pub(super) slots: Range<usize>,
	pub(super) slot_layout: PackedLayoutMetadata,
	pub(super) code: Range<usize>,
	pub(super) native: Option<&'static NativeBinding>,
	pub(super) component: Option<usize>,
	pub(super) fields: Range<usize>,
}

impl FunctionMetadata {
	pub(super) fn view<'a>(&self, image: &'a [u8], offsets: &'a [u32]) -> Function<'a> {
		Function {
			name: &image[self.name.clone()],
			returns: &image[self.returns.clone()],
			parameter_count: self.parameter_count,
			slots: self.slot_layout.view(&image[self.slots.clone()], offsets),
			code: &image[self.code.clone()],
			native: self.native,
			component: self.component,
			fields: &image[self.fields.clone()],
		}
	}
}
