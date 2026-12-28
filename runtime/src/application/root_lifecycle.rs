use super::{ApplicationRuntime, ComponentDescription, ComponentLifecycle};
use crate::scheduler::TimerTick;
use alloc::{string::String, vec::Vec};
use core::convert::Infallible;

pub(super) struct RootLifecycle(pub Option<Vec<u64>>);

impl ComponentLifecycle<String, (), (), Vec<u64>, TimerTick> for RootLifecycle {
	type InitializationError = Infallible;
	type Fault = Infallible;

	fn initialize(
		&mut self,
		_: u64,
		_: &ComponentDescription<String, (), ()>,
		_: &mut ApplicationRuntime<TimerTick>,
	) -> Result<Vec<u64>, Infallible> {
		Ok(self.0.take().expect("prepared root state"))
	}

	fn describe_children(
		&mut self,
		_: u64,
		_: &Vec<u64>,
		_: &ComponentDescription<String, (), ()>,
	) -> Result<Vec<ComponentDescription<String, (), ()>>, Infallible> {
		Ok(Vec::new())
	}

	fn remove(&mut self, _: u64, _: Option<Vec<u64>>) {}

	fn child_failed(
		&mut self,
		_: u64,
		_: ComponentDescription<String, (), ()>,
		error: Infallible,
		_: &mut ApplicationRuntime<TimerTick>,
	) {
		match error {}
	}
}
