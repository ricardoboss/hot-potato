use alloc::{format, string::String, vec::Vec};

use super::ComponentDescription;
use crate::{
	ExecutionLimits, Program,
	vm::{VmDescription, execute_root_description},
};

pub(crate) struct PreparedRoot {
	pub description: ComponentDescription<String, Vec<u8>, Vec<u8>>,
	pub state: Vec<u8>,
	pub index: usize,
}

impl PreparedRoot {
	pub fn evaluate(program: &Program<'_>, limits: ExecutionLimits) -> Result<Self, String> {
		let entry = program
			.entry_point()
			.ok_or("missing application entry point")?;
		let value = execute_root_description(program, entry, limits).map_err(|error| {
			let name = program
				.function(error.function_index)
				.expect("verified function index")
				.name();
			format!("{name} +{}: {}", error.offset, error.message)
		})?;
		let index = value.component;
		let layout = &program.component(index).expect("verified component index");
		let state = layout.allocate_state()?;
		Ok(Self {
			description: Self::describe(program, value)?,
			state,
			index,
		})
	}

	pub(super) fn describe(
		program: &Program<'_>,
		description: VmDescription,
	) -> Result<ComponentDescription<String, Vec<u8>, Vec<u8>>, String> {
		let layout = program
			.component(description.component)
			.ok_or("invalid component description")?;
		let mut name = String::new();
		name.try_reserve_exact(layout.name().len())
			.map_err(|_| "out of memory")?;
		name.push_str(layout.name());
		Ok(ComponentDescription {
			component_type: name,
			key: description.key,
			configuration: description.configuration,
			connections: description.connections,
			failure_handler: description.failure_handler,
			code_identity: *layout.code_identity(),
		})
	}
}
