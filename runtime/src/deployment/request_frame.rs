use super::FrameHeader;
use alloc::vec::Vec;

pub struct RequestFrame {
	pub header: FrameHeader,
	pub payload: Vec<u8>,
}
