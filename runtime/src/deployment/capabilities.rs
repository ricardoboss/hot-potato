use alloc::vec::Vec;

use super::{MAX_PAYLOAD, patch::PATCH_VERSION};
use crate::application::ApplicationLimits;

pub(crate) fn encode(boot: Option<super::BootDiagnostics>) -> Result<Vec<u8>, &'static str> {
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
	let mut extended_bindings = Vec::new();
	for binding in crate::generated_bindings::BINDINGS {
		let extended = binding.contextual
			|| binding.return_layout.len() > 1
			|| binding
				.return_layout
				.iter()
				.chain(binding.parameters)
				.any(|ty| (*ty as u8) > crate::ScalarType::U64 as u8);
		let bindings = if extended {
			&mut extended_bindings
		} else {
			&mut bindings
		};
		let name = binding.name.as_bytes();
		let result_bytes = if binding.return_layout.len() > 1 {
			3 + binding.return_layout.len()
		} else {
			1
		};
		let length = u16::try_from(
			name.len() + binding.parameters.len() + 5 + result_bytes + usize::from(extended),
		)
		.map_err(|_| "invalid native binding length")?;
		bindings
			.try_reserve(usize::from(length) + 2)
			.map_err(|_| "out of memory")?;
		bindings.extend_from_slice(&length.to_le_bytes());
		bindings.extend_from_slice(&(name.len() as u16).to_le_bytes());
		bindings.extend_from_slice(name);
		match binding.return_layout {
			[] => bindings.push(0),
			[ty] => bindings.push(*ty as u8),
			words => {
				bindings.push(255);
				bindings.extend_from_slice(&(words.len() as u16).to_le_bytes());
				bindings.extend(words.iter().map(|&word| word as u8));
			},
		}
		bindings.extend_from_slice(&(binding.parameters.len() as u16).to_le_bytes());
		bindings.extend(binding.parameters.iter().map(|&ty| ty as u8));
		bindings.push(binding.effects);
		if extended {
			bindings.push(u8::from(binding.contextual));
		}
	}
	field(&mut payload, 5, &bindings)?;
	if !extended_bindings.is_empty() {
		field(&mut payload, 6, &extended_bindings)?;
	}

	if let Some(boot) = boot {
		payload.try_reserve(11).map_err(|_| "out of memory")?;
		payload.extend_from_slice(&boot.encode());
	}

	field(&mut payload, 9, &[super::RESTART])?;
	field(&mut payload, 10, &[1, 2, 3, 4, 5, 6, 7, 8, 9])?;

	advertise_limits(&mut payload, ApplicationLimits::default())?;

	Ok(payload)
}

fn advertise_limits(payload: &mut Vec<u8>, limits: ApplicationLimits) -> Result<(), &'static str> {
	let values = [
		limits.event_handlers,
		limits.event_sources,
		limits.event_subscriptions,
		limits.native_jobs,
		limits.timers,
		limits.components,
		limits.component_depth,
		limits.objects,
		limits.object_bytes,
		limits.execution.instructions,
		limits.execution.call_depth,
		limits.execution.stack_values,
		limits.execution.local_bytes,
	];
	let mut encoded = [0; 13 * 5];
	for (index, (bytes, value)) in encoded
		.as_chunks_mut::<5>()
		.0
		.iter_mut()
		.zip(values)
		.enumerate()
	{
		bytes[0] = (index + 1) as u8;
		bytes[1..].copy_from_slice(
			&u32::try_from(value)
				.map_err(|_| "invalid resource limit")?
				.to_le_bytes(),
		);
	}

	field(payload, 11, &encoded)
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
