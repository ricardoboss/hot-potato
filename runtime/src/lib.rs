#![no_std]
#![forbid(unsafe_code)]

extern crate alloc;

mod bytecode;
mod instruction;
mod scalar;
mod vm;

pub use bytecode::{Function, Program};
pub use scalar::ScalarType;
pub use vm::{ExecutionError, ExecutionLimits, execute};
