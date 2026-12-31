use crate::ScalarType;

#[derive(Clone, Copy)]
pub(super) enum ExecutionOutput<'a> {
	Words,
	Debug,
	List(&'a [ScalarType]),
	Descriptions,
	RootDescription,
}

impl<'a> ExecutionOutput<'a> {
	pub(super) fn list_layout(self) -> Option<&'a [ScalarType]> {
		match self {
			Self::Words | Self::Debug | Self::RootDescription => None,
			Self::List(layout) => Some(layout),
			Self::Descriptions => Some(&[ScalarType::ComponentDescription]),
		}
	}
}
