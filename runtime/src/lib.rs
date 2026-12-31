#![no_std]
#![forbid(unsafe_code)]

extern crate alloc;

#[cfg(feature = "native-worker")]
extern crate std;
#[cfg(feature = "native-worker")]
pub mod worker;

pub mod application;
mod bytecode;
mod debug_result_kind;
mod debug_result_type;
mod debug_text;
pub mod deployment;
mod instruction;
pub mod memory;
mod named_invocation;
mod native_binding;
mod native_context;
mod native_direct_invoke;
mod native_functions;
mod native_invoke;
mod native_registry;
mod native_value_access;
mod native_value_context;
pub mod persistent;
mod generated_bindings {
	include!("generated_bindings.rs");
}
mod scalar;
pub mod scheduler;
mod vm;

pub use bytecode::{ComponentType, Function, Program, ValueLayout};

pub const BYTECODE_VERSION: u16 = 1;

pub fn product_version() -> &'static str {
	option_env!("HOT_POTATO_BUILD_VERSION")
		.unwrap_or(include_str!("../../VERSION"))
		.trim()
}
pub use named_invocation::invoke_local;
pub use native_binding::NativeBinding;
pub use native_context::NativeContext;
pub use native_direct_invoke::NativeDirectInvoke;
pub use native_invoke::NativeInvoke;
pub use native_value_access::NativeValueAccess;
pub use native_value_context::NativeValueContext;
pub use scalar::ScalarType;
pub use vm::{
	ExecutionError, ExecutionLimits, execute, execute_component, execute_component_words,
	execute_list, execute_words,
};
