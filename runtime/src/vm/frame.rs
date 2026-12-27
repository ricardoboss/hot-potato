#[derive(Clone, Copy)]
pub(super) struct Frame {
	pub(super) function: usize,
	pub(super) pc: usize,
	pub(super) stack_base: usize,
	pub(super) local_base: usize,
}
