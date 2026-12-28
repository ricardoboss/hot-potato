use core::ops::Range;

use crate::{NativeBinding, ScalarType};

use super::Function;

#[derive(Debug)]
pub(super) struct FunctionMetadata {
	pub(super) name: Range<usize>,
	pub(super) return_type: ScalarType,
	pub(super) parameter_count: usize,
	pub(super) slots: Range<usize>,
	pub(super) code: Range<usize>,
	pub(super) native: Option<&'static NativeBinding>,
	pub(super) component: Option<usize>,
	pub(super) fields: Range<usize>,
}

impl FunctionMetadata {
	pub(super) fn view<'a>(&self, image: &'a [u8]) -> Function<'a> {
		Function {
			name: &image[self.name.clone()],
			return_type: self.return_type,
			parameter_count: self.parameter_count,
			slots: &image[self.slots.clone()],
			code: &image[self.code.clone()],
			native: self.native,
			component: self.component,
			fields: &image[self.fields.clone()],
		}
	}
}
