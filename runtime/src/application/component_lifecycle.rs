use alloc::vec::Vec;

use super::ComponentDescription;

pub trait ComponentLifecycle<T, K, C, S> {
	type InitializationError;
	type Fault;

	fn initialize(
		&mut self,
		id: u64,
		description: &ComponentDescription<T, K, C>,
	) -> Result<S, Self::InitializationError>;
	fn describe_children(
		&mut self,
		id: u64,
		state: &S,
		description: &ComponentDescription<T, K, C>,
	) -> Result<Vec<ComponentDescription<T, K, C>>, Self::Fault>;
	/// Invalidate resources and perform deterministic, nonblocking cleanup.
	fn remove(&mut self, id: u64, state: Option<S>);
	fn child_failed(
		&mut self,
		parent: u64,
		description: ComponentDescription<T, K, C>,
		error: Self::InitializationError,
	);
}
