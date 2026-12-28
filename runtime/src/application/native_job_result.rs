use alloc::vec::Vec;

use super::OwnedPayload;

#[derive(Debug)]
pub enum NativeJobResult {
	Inline(Vec<u64>),
	Owned(OwnedPayload),
}
