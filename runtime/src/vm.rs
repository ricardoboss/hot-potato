mod description;
mod execution_error;
mod execution_limits;
mod execution_output;
mod frame;
mod machine;

pub(crate) use description::VmDescription;
pub use execution_error::ExecutionError;
pub use execution_limits::ExecutionLimits;
pub use machine::{
	execute, execute_component, execute_component_words, execute_list, execute_words,
};
pub(crate) use machine::{
	execute_component_debug, execute_component_descriptions, execute_component_words_with_context,
	execute_debug, execute_root_description, snapshot_description,
};
