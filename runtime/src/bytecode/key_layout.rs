use crate::ScalarType;
use alloc::vec::Vec;
use core::ops::Range;

#[derive(Debug)]
pub(super) struct KeyLayout {
	pub name: Range<usize>,
	pub words: Vec<ScalarType>,
}
