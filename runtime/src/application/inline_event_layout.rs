use crate::ScalarType;
use alloc::vec::Vec;

pub struct InlineEventLayout {
	pub declaration: Option<u16>,
	pub words: Vec<ScalarType>,
}
