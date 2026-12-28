use alloc::vec::Vec;

use super::ObjectHandle;

pub(super) struct ObjectEntry {
	pub(super) handle: ObjectHandle,
	pub(super) owner: u64,
	pub(super) layout: u32,
	pub(super) bytes: Vec<u8>,
	pub(super) charge: usize,
}
