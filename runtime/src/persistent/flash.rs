/// Exclusive access to the application partition. Offsets are relative to that partition.
pub trait AppFlash {
	fn capacity(&self) -> usize;
	fn erase_size(&self) -> usize;
	fn read(&mut self, offset: usize, bytes: &mut [u8]) -> Result<(), &'static str>;
	fn erase(&mut self, offset: usize, length: usize) -> Result<(), &'static str>;
	fn write(&mut self, offset: usize, bytes: &[u8]) -> Result<(), &'static str>;
}
