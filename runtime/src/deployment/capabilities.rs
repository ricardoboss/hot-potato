use alloc::vec::Vec;

use super::{MAX_PAYLOAD, patch::PATCH_VERSION};

pub(crate) fn encode() -> Result<Vec<u8>, &'static str> {
	let version = crate::product_version().as_bytes();
	let length = u16::try_from(version.len()).map_err(|_| "invalid product version")?;
	let mut payload = Vec::new();
	payload
		.try_reserve_exact(version.len() + 10)
		.map_err(|_| "out of memory")?;
	payload.extend_from_slice(&length.to_le_bytes());
	payload.extend_from_slice(version);
	payload.push(1);
	payload.extend_from_slice(&crate::BYTECODE_VERSION.to_le_bytes());
	payload.push(PATCH_VERSION);
	payload.extend_from_slice(&(MAX_PAYLOAD as u32).to_le_bytes());

	Ok(payload)
}
