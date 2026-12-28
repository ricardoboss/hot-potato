use core::ops::Range;

#[derive(Debug)]
pub(super) struct EventLayout {
	pub words: Range<usize>,
	pub coalescing: bool,
}
