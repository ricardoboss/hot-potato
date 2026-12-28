use alloc::vec::Vec;

/// The owned immutable result of evaluating a component description.
pub(crate) struct VmDescription {
	pub component: usize,
	pub configuration: Vec<u8>,
}
