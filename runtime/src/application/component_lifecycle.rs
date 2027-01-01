use alloc::vec::Vec;

use super::{ApplicationRuntime, ComponentDescription};

pub trait ComponentLifecycle<T, K, C, S, P, J = ()> {
	type InitializationError;
	type Fault;

	fn preserves_instance(
		&self,
		old: &ComponentDescription<T, K, C>,
		new: &ComponentDescription<T, K, C>,
	) -> bool
	where
		T: Eq,
		K: Eq,
		C: Eq,
	{
		old.preserves_instance(new)
	}

	fn configuration_changed(
		&mut self,
		_: u64,
		_: &mut S,
		_: &mut C,
		_: &ComponentDescription<T, K, C>,
		_: &mut ApplicationRuntime<P, J>,
	) -> Result<(), Self::Fault> {
		Ok(())
	}

	/// Establish the descriptor's event wiring before initialization or child evaluation.
	fn configure_connections(
		&mut self,
		_: u64,
		_: &mut ComponentDescription<T, K, C>,
		_: &mut ApplicationRuntime<P, J>,
	) -> Result<(), Self::InitializationError> {
		Ok(())
	}

	fn initialize(
		&mut self,
		id: u64,
		description: &ComponentDescription<T, K, C>,
		runtime: &mut ApplicationRuntime<P, J>,
	) -> Result<S, Self::InitializationError>;
	fn describe_children(
		&mut self,
		id: u64,
		state: &mut S,
		description: &ComponentDescription<T, K, C>,
		runtime: &mut ApplicationRuntime<P, J>,
	) -> Result<Vec<ComponentDescription<T, K, C>>, Self::Fault>;
	/// Perform deterministic, nonblocking cleanup after runtime resource invalidation.
	fn remove(&mut self, id: u64, state: Option<S>);
	/// Observe an initialization failure after invalidating the failed child's resources.
	fn child_failed(
		&mut self,
		parent: u64,
		parent_state: &mut S,
		parent_description: &ComponentDescription<T, K, C>,
		description: ComponentDescription<T, K, C>,
		error: Self::InitializationError,
		runtime: &mut ApplicationRuntime<P, J>,
	) -> Result<(), Self::Fault>;
}
