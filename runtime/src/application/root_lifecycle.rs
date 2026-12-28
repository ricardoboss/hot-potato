use super::{ApplicationRuntime, ComponentDescription, ComponentLifecycle};
use crate::{
	ExecutionLimits, NativeContext, Program, scheduler::TimerTick,
	vm::execute_component_words_with_context,
};
use alloc::{format, string::String, vec::Vec};
use core::convert::Infallible;

pub(super) struct RootLifecycle<'a, 'image>(
	pub Option<(&'a Program<'image>, usize, Vec<u8>, ExecutionLimits, u64)>,
);

impl ComponentLifecycle<String, (), (), Vec<u8>, TimerTick> for RootLifecycle<'_, '_> {
	type InitializationError = String;
	type Fault = Infallible;

	fn initialize(
		&mut self,
		owner: u64,
		_: &ComponentDescription<String, (), ()>,
		runtime: &mut ApplicationRuntime<TimerTick>,
	) -> Result<Vec<u8>, String> {
		let (program, component, mut state, limits, now) =
			self.0.take().expect("prepared root state");
		if let Some((index, function)) = program.functions().enumerate().find(|(_, function)| {
			function.is_initializer() && function.component() == Some(component)
		}) {
			let (timers, scheduler) = runtime.timers().ok_or("application is stopped")?;
			let context = NativeContext::new(owner, now, timers, scheduler);
			let words = execute_component_words_with_context(
				program,
				component,
				index,
				&mut state,
				&[],
				limits,
				Some(context),
			)
			.map_err(|error| crate::named_invocation::format_fault(program, error))?;
			if let Some(error) = function.initialization_failure(&words)? {
				return Err(format!("{}: {error}", function.name()));
			}
		}

		Ok(state)
	}

	fn describe_children(
		&mut self,
		_: u64,
		_: &Vec<u8>,
		_: &ComponentDescription<String, (), ()>,
	) -> Result<Vec<ComponentDescription<String, (), ()>>, Infallible> {
		Ok(Vec::new())
	}

	fn remove(&mut self, _: u64, _: Option<Vec<u8>>) {}

	fn child_failed(
		&mut self,
		_: u64,
		_: ComponentDescription<String, (), ()>,
		_error: String,
		_: &mut ApplicationRuntime<TimerTick>,
	) {
	}
}
