use alloc::{format, string::String, vec::Vec};

use super::ComponentDescription;
use crate::{ExecutionLimits, Program, execute};

pub(super) struct PreparedRoot {
	pub description: ComponentDescription<String, (), ()>,
	pub state: Vec<u8>,
	pub index: usize,
}

impl PreparedRoot {
	pub fn evaluate(program: &Program<'_>, limits: ExecutionLimits) -> Result<Self, String> {
		let entry = program
			.entry_point()
			.ok_or("missing application entry point")?;
		let value = execute(program, entry, &[], limits)
			.map_err(|error| {
				let name = program
					.function(error.function_index)
					.expect("verified function index")
					.name();
				format!("{name} +{}: {}", error.offset, error.message)
			})?
			.ok_or("missing root component description")?;
		let index = program
			.component_description_index(value)
			.ok_or("invalid root component description")?;
		let layout = &program.component(index).expect("verified component index");
		let state = layout.allocate_state()?;
		Ok(Self {
			description: Self::describe(program, index)?,
			state,
			index,
		})
	}

	pub(super) fn describe(
		program: &Program<'_>,
		index: usize,
	) -> Result<ComponentDescription<String, (), ()>, String> {
		let layout = program
			.component(index)
			.ok_or("invalid component description")?;
		let mut name = String::new();
		name.try_reserve_exact(layout.name().len())
			.map_err(|_| "out of memory")?;
		name.push_str(layout.name());
		Ok(ComponentDescription {
			component_type: name,
			key: None,
			configuration: (),
			code_identity: *layout.code_identity(),
		})
	}
}
