use esp_idf_svc::partition::EspPartition;
use hotpotato_vm::persistent::AppFlash;
use std::sync::atomic::{AtomicBool, Ordering};

const LABEL: &str = "hp_apps";
const EXPECTED_OFFSET: usize = 0x190000;
const EXPECTED_SIZE: usize = 0x270000;
static CLAIMED: AtomicBool = AtomicBool::new(false);

pub struct AppPartition(EspPartition);

impl AppPartition {
	#[allow(unsafe_code)]
	pub fn open() -> Result<Self, &'static str> {
		if CLAIMED.swap(true, Ordering::AcqRel) {
			return Err("app partition already claimed");
		}

		// SAFETY: this is the only constructor for the named partition in the runtime.
		// CLAIMED enforces exclusive ownership for the device lifetime; the handle never escapes.
		let partition = unsafe { EspPartition::new(LABEL) }
			.map_err(|_| "could not open app partition")?
			.ok_or("app partition missing")?;
		if partition.label() != LABEL
			|| partition.address() != EXPECTED_OFFSET
			|| partition.size() != EXPECTED_SIZE
			|| partition.encrypted()
			|| partition.readonly()
		{
			return Err("unexpected app partition layout");
		}

		Ok(Self(partition))
	}

	fn check(&self, offset: usize, length: usize) -> Result<(), &'static str> {
		if offset
			.checked_add(length)
			.is_none_or(|end| end > self.0.size())
		{
			return Err("app flash range out of bounds");
		}

		Ok(())
	}
}

impl AppFlash for AppPartition {
	fn capacity(&self) -> usize {
		self.0.size()
	}
	fn erase_size(&self) -> usize {
		self.0.erase_size()
	}

	fn read(&mut self, offset: usize, bytes: &mut [u8]) -> Result<(), &'static str> {
		self.check(offset, bytes.len())?;
		self.0
			.read(offset, bytes)
			.map_err(|_| "app flash read failed")
	}

	fn erase(&mut self, offset: usize, length: usize) -> Result<(), &'static str> {
		self.check(offset, length)?;
		self.0
			.erase(offset, length)
			.map_err(|_| "app flash erase failed")
	}

	fn write(&mut self, offset: usize, bytes: &[u8]) -> Result<(), &'static str> {
		self.check(offset, bytes.len())?;
		self.0
			.write(offset, bytes)
			.map_err(|_| "app flash write failed")
	}
}
