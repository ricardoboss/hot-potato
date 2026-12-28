use alloc::vec::Vec;

use super::{MAX_PAYLOAD, patch::PATCH_VERSION};

pub(crate) fn encode() -> Result<Vec<u8>, &'static str> {
	let version = crate::product_version().as_bytes();
	let mut payload = Vec::new();
	payload
		.try_reserve_exact(version.len() + 19)
		.map_err(|_| "out of memory")?;
	field(&mut payload, 1, version)?;
	field(&mut payload, 2, &crate::BYTECODE_VERSION.to_le_bytes())?;
	field(&mut payload, 3, &[PATCH_VERSION])?;
	field(&mut payload, 4, &(MAX_PAYLOAD as u32).to_le_bytes())?;
	let mut bindings = Vec::new();
	for binding in crate::generated_bindings::BINDINGS {
		let name = binding.name.as_bytes();
		let length = u16::try_from(name.len() + binding.parameters.len() + 6)
			.map_err(|_| "invalid native binding length")?;
		bindings
			.try_reserve(usize::from(length) + 2)
			.map_err(|_| "out of memory")?;
		bindings.extend_from_slice(&length.to_le_bytes());
		bindings.extend_from_slice(&(name.len() as u16).to_le_bytes());
		bindings.extend_from_slice(name);
		bindings.push(binding.return_type as u8);
		bindings.extend_from_slice(&(binding.parameters.len() as u16).to_le_bytes());
		bindings.extend(binding.parameters.iter().map(|&ty| ty as u8));
		bindings.push(binding.effects);
	}
	field(&mut payload, 5, &bindings)?;

	Ok(payload)
}

fn field(payload: &mut Vec<u8>, id: u8, value: &[u8]) -> Result<(), &'static str> {
	let length = u16::try_from(value.len()).map_err(|_| "invalid capability length")?;
	payload
		.try_reserve(value.len() + 3)
		.map_err(|_| "out of memory")?;
	payload.push(id);
	payload.extend_from_slice(&length.to_le_bytes());
	payload.extend_from_slice(value);

	Ok(())
}
