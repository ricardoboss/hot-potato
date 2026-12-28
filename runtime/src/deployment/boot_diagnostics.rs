use super::ResetCause;

#[derive(Clone, Copy, Debug)]
pub struct BootDiagnostics {
	pub reason: ResetCause,
	pub main_stack_bytes: u32,
}

impl BootDiagnostics {
	/// The same optional TLV fields appear in RuntimeStarted and Ping.
	pub fn encode(self) -> [u8; 11] {
		let mut bytes = [7, 1, 0, self.reason as u8, 8, 4, 0, 0, 0, 0, 0];
		bytes[7..].copy_from_slice(&self.main_stack_bytes.to_le_bytes());
		bytes
	}
}
