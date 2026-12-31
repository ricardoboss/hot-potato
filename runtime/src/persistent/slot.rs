use sha2::{Digest, Sha256};

const MAGIC: &[u8; 8] = b"HPAPP001";
const RECORD_LENGTH: usize = 52;
const GENERATION_OFFSET: usize = 8;
const LENGTH_OFFSET: usize = 16;
const DIGEST_OFFSET: usize = 20;

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub(super) struct Slot {
	pub index: usize,
	pub generation: u64,
	pub length: usize,
	pub digest: [u8; 32],
}

impl Slot {
	pub const HEADER_LENGTH: usize = RECORD_LENGTH + 32;

	pub fn encode(self) -> [u8; Self::HEADER_LENGTH] {
		let mut bytes = [0; Self::HEADER_LENGTH];
		bytes[..GENERATION_OFFSET].copy_from_slice(MAGIC);
		bytes[GENERATION_OFFSET..LENGTH_OFFSET].copy_from_slice(&self.generation.to_le_bytes());
		bytes[LENGTH_OFFSET..DIGEST_OFFSET].copy_from_slice(&(self.length as u32).to_le_bytes());
		bytes[DIGEST_OFFSET..RECORD_LENGTH].copy_from_slice(&self.digest);
		let checksum: [u8; 32] = Sha256::digest(&bytes[..RECORD_LENGTH]).into();
		bytes[RECORD_LENGTH..].copy_from_slice(&checksum);
		bytes
	}

	pub fn decode(index: usize, bytes: &[u8; Self::HEADER_LENGTH], maximum: usize) -> Option<Self> {
		if &bytes[..GENERATION_OFFSET] != MAGIC
			|| Sha256::digest(&bytes[..RECORD_LENGTH]).as_slice() != &bytes[RECORD_LENGTH..]
		{
			return None;
		}

		let generation =
			u64::from_le_bytes(bytes[GENERATION_OFFSET..LENGTH_OFFSET].try_into().ok()?);
		let length =
			u32::from_le_bytes(bytes[LENGTH_OFFSET..DIGEST_OFFSET].try_into().ok()?) as usize;
		if generation == 0 || length == 0 || length > maximum {
			return None;
		}

		Some(Self {
			index,
			generation,
			length,
			digest: bytes[DIGEST_OFFSET..RECORD_LENGTH].try_into().ok()?,
		})
	}
}
