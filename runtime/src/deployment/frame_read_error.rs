#[derive(Debug, Eq, PartialEq)]
pub struct FrameReadError {
	pub correlation_id: u32,
	pub message: &'static str,
}
