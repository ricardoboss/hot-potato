use core::ops::Range;

use super::{ComponentType, packed_layout_metadata::PackedLayoutMetadata};

#[derive(Debug)]
pub(super) struct ComponentMetadata {
	pub(super) name: Range<usize>,
	pub(super) code_identity: Range<usize>,
	pub(super) layout_identity: Option<Range<usize>>,
	pub(super) fields: Range<usize>,
	pub(super) field_layout: PackedLayoutMetadata,
	pub(super) initializers: Range<usize>,
	pub(super) configuration: Option<(Range<usize>, PackedLayoutMetadata)>,
	pub(super) events: Range<usize>,
}

impl ComponentMetadata {
	pub(super) fn view<'a>(&self, image: &'a [u8], offsets: &'a [u32]) -> ComponentType<'a> {
		ComponentType {
			name: core::str::from_utf8(&image[self.name.clone()]).expect("verified component name"),
			code_identity: image[self.code_identity.clone()]
				.try_into()
				.expect("verified component identity"),
			layout_identity: self.layout_identity.as_ref().map(|range| {
				image[range.clone()]
					.try_into()
					.expect("verified layout identity")
			}),
			fields: self.field_layout.view(&image[self.fields.clone()], offsets),
			initializers: &image[self.initializers.clone()],
			configuration: self
				.configuration
				.as_ref()
				.map(|(types, layout)| layout.view(&image[types.clone()], offsets)),
		}
	}
}
