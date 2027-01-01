use super::MAX_PAYLOAD;

pub struct FrameHeader {
	pub command: u8,
	pub correlation_id: u32,
	pub length: usize,
	pub checksum: u32,
}

impl FrameHeader {
	pub const MAGIC: [u8; 4] = *b"HPD2";
	pub const SIZE: usize = 17;

	pub fn new(command: u8, correlation_id: u32, payload: &[u8]) -> Self {
		Self {
			command,
			correlation_id,
			length: payload.len(),
			checksum: Self::checksum(payload),
		}
	}

	pub fn encode(&self) -> [u8; Self::SIZE] {
		let mut bytes = [0; Self::SIZE];
		bytes[..4].copy_from_slice(&Self::MAGIC);
		bytes[4] = self.command;
		bytes[5..9].copy_from_slice(&(self.length as u32).to_le_bytes());
		bytes[9..13].copy_from_slice(&self.checksum.to_le_bytes());
		bytes[13..17].copy_from_slice(&self.correlation_id.to_le_bytes());

		bytes
	}

	pub fn decode(bytes: &[u8; Self::SIZE]) -> Option<Self> {
		let length = u32::from_le_bytes(bytes[5..9].try_into().ok()?) as usize;

		if bytes[..4] != Self::MAGIC || length > MAX_PAYLOAD {
			return None;
		}

		Some(Self {
			command: bytes[4],
			length,
			checksum: u32::from_le_bytes(bytes[9..13].try_into().ok()?),
			correlation_id: u32::from_le_bytes(bytes[13..17].try_into().ok()?),
		})
	}

	pub fn verify(&self, payload: &[u8]) -> bool {
		self.length == payload.len() && self.checksum == Self::checksum(payload)
	}

	fn checksum(payload: &[u8]) -> u32 {
		let mut crc = !0u32;

		for byte in payload {
			crc ^= u32::from(*byte);

			for _ in 0..8 {
				crc = (crc >> 1) ^ (0xedb88320 & 0u32.wrapping_sub(crc & 1));
			}
		}

		!crc
	}
}
