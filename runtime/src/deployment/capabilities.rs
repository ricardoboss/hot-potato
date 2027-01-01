use alloc::vec::Vec;

use super::{MAX_PAYLOAD, patch::PATCH_VERSION};
use crate::{application::ApplicationLimits, native_registry::NativeRegistry};

const OWNED_LISTS: u8 = 1;
const CONFIGURED_COMPONENTS: u8 = 2;
const TYPED_COMPONENT_KEYS: u8 = 3;
const COMPONENT_EVENTS: u8 = 4;
const CHAINED_EVENT_CONNECTIONS: u8 = 5;
const OPTIONAL_LIST_HANDLES: u8 = 6;
const OWNED_EVENT_PAYLOADS: u8 = 7;
const NATIVE_JOBS: u8 = 8;
const OWNED_NATIVE_JOBS: u8 = 9;
const APPLICATION_RESOURCE_LIMITS: u8 = 10;
const INITIALIZATION_FAILURE_CALLBACKS: u8 = 11;
const OWNED_STRINGS: u8 = 12;
const NATIVE_VALUE_BINDINGS: u8 = 13;
const ABSOLUTE_UTC_JOBS: u8 = 14;
const STRUCTURED_DEBUG_RESULTS: u8 = 15;
const RELOAD_LAYOUTS: u8 = 16;
const CONFIGURATION_UPDATES: u8 = 17;
const BITWISE_OPERATIONS: u8 = 18;
const INDEXED_INLINE_STORAGE: u8 = 19;

pub(crate) fn encode(
	boot: Option<super::BootDiagnostics>,
	registry: NativeRegistry,
	target_commands: &[u8],
) -> Result<Vec<u8>, &'static str> {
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
	let mut value_bindings = Vec::new();
	for binding in registry.iter() {
		let access = binding.value_access();
		let extended = access.is_some()
			|| binding.contextual
			|| binding.return_layout.len() > 1
			|| binding
				.return_layout
				.iter()
				.chain(binding.parameters)
				.any(|ty| (*ty as u8) > crate::ScalarType::U64 as u8);
		let bindings = if access.is_some() {
			&mut value_bindings
		} else if extended {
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
			name.len()
				+ binding.parameters.len()
				+ 5 + result_bytes
				+ usize::from(extended)
				+ access.map_or(0, |slots| slots.len()),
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
		if let Some(access) = access {
			bindings.extend(access.iter().map(|&kind| kind as u8));
		}
	}
	field(&mut payload, 5, &bindings)?;
	if !extended_bindings.is_empty() {
		field(&mut payload, 6, &extended_bindings)?;
	}
	if !value_bindings.is_empty() {
		field(&mut payload, 12, &value_bindings)?;
	}

	if let Some(boot) = boot {
		payload.try_reserve(11).map_err(|_| "out of memory")?;
		payload.extend_from_slice(&boot.encode());
	}

	let mut commands = Vec::new();
	commands
		.try_reserve_exact(1 + target_commands.len())
		.map_err(|_| "out of memory")?;
	commands.push(super::RESTART);
	commands.extend_from_slice(target_commands);
	field(&mut payload, 9, &commands)?;
	field(
		&mut payload,
		10,
		&[
			OWNED_LISTS,
			CONFIGURED_COMPONENTS,
			TYPED_COMPONENT_KEYS,
			COMPONENT_EVENTS,
			CHAINED_EVENT_CONNECTIONS,
			OPTIONAL_LIST_HANDLES,
			OWNED_EVENT_PAYLOADS,
			NATIVE_JOBS,
			OWNED_NATIVE_JOBS,
			APPLICATION_RESOURCE_LIMITS,
			INITIALIZATION_FAILURE_CALLBACKS,
			OWNED_STRINGS,
			NATIVE_VALUE_BINDINGS,
			ABSOLUTE_UTC_JOBS,
			STRUCTURED_DEBUG_RESULTS,
			RELOAD_LAYOUTS,
			CONFIGURATION_UPDATES,
			BITWISE_OPERATIONS,
			INDEXED_INLINE_STORAGE,
		],
	)?;

	advertise_limits(&mut payload, ApplicationLimits::default())?;

	Ok(payload)
}

fn advertise_limits(payload: &mut Vec<u8>, limits: ApplicationLimits) -> Result<(), &'static str> {
	let values = limits.values();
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
