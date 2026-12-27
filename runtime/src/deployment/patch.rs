use alloc::vec::Vec;
use sha2::{Digest, Sha256};

use crate::bytecode::Reader;

use super::{DeploymentError, MAX_PAYLOAD};

pub const PATCH_VERSION: u8 = 1;

pub(crate) fn fingerprint(image: &[u8]) -> [u8; 32] {
	Sha256::digest(image).into()
}

pub(crate) fn reconstruct(
	base: &[u8],
	base_hash: &[u8; 32],
	patch: &[u8],
) -> Result<(Vec<u8>, [u8; 32]), DeploymentError> {
	let mut reader = Reader::at(patch, 0);
	if reader.u8()? != PATCH_VERSION {
		return Err("unsupported patch version".into());
	}

	let expected_base = reader.take(32)?;
	let expected_result = reader.take(32)?;
	let length = usize::from(reader.u16()?);
	if length > MAX_PAYLOAD {
		return Err("patch image exceeds memory budget".into());
	}

	if base.is_empty() || expected_base != base_hash {
		return Err(DeploymentError::BaseMismatch);
	}

	let mut image = Vec::new();
	image
		.try_reserve_exact(length)
		.map_err(|_| "out of memory")?;
	while reader.offset() < patch.len() {
		let bytes = match reader.u8()? {
			0 => {
				let offset = usize::from(reader.u16()?);
				let count = usize::from(reader.u16()?);

				base.get(offset..offset + count)
					.ok_or("invalid patch copy range")?
			},
			1 => {
				let count = usize::from(reader.u16()?);

				reader.take(count)?
			},
			_ => return Err("invalid patch operation".into()),
		};
		if bytes.is_empty() || bytes.len() > length - image.len() {
			return Err("invalid patch output length".into());
		}

		image.extend_from_slice(bytes);
	}

	if image.len() != length {
		return Err("incomplete patch image".into());
	}

	let hash = fingerprint(&image);
	if expected_result != hash {
		return Err("invalid patch image fingerprint".into());
	}

	Ok((image, hash))
}
