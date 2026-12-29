use crate::{
	ExecutionError, ExecutionLimits,
	memory::ObjectStore,
	scheduler::{Delivery, Handler, Scheduler, TimerQueue},
};
use alloc::vec::Vec;

use super::{
	ApplicationRuntime, ApplicationState, ComponentDescription, ComponentError, ComponentInstance,
	ComponentLifecycle, InlineEventRegistry, RebuildRequests,
};

/// Reconcile at an application event boundary, never while a handler is executing.
pub struct ComponentTree<T, K, C, S> {
	root: Option<ComponentInstance<T, K, C, S>>,
	generation: u32,
	next_id: u32,
	max_components: usize,
	max_depth: usize,
}

type Node<T, K, C, S> = ComponentInstance<T, K, C, S>;
type Outcome<T, K, C, V, E, F> = Result<V, ComponentError<T, K, C, E, F>>;
type NodeOutcome<T, K, C, S, E, F> = Outcome<T, K, C, Node<T, K, C, S>, E, F>;

impl<T: Eq, K: Eq, C: Eq, S> ComponentTree<T, K, C, S> {
	pub fn new(max_components: usize, max_depth: usize) -> Self {
		Self {
			root: None,
			generation: crate::scheduler::next_generation(),
			next_id: 0,
			max_components,
			max_depth,
		}
	}

	pub fn root(&self) -> Option<&Node<T, K, C, S>> {
		self.root.as_ref()
	}

	pub fn unique_instance(
		&self,
		mut matches: impl FnMut(&Node<T, K, C, S>) -> bool,
	) -> Result<Option<u64>, &'static str> {
		fn visit<T, K, C, S>(
			node: &Node<T, K, C, S>,
			matches: &mut impl FnMut(&Node<T, K, C, S>) -> bool,
			found: &mut Option<u64>,
		) -> Result<(), &'static str> {
			if matches(node) && found.replace(node.id).is_some() {
				return Err("multiple active component instances match");
			}
			for child in &node.children {
				visit(child, matches, found)?;
			}
			Ok(())
		}
		let mut found = None;
		if let Some(root) = &self.root {
			visit(root, &mut matches, &mut found)?;
		}
		Ok(found)
	}

	pub fn state_mut(&mut self, id: u64) -> Option<&mut S> {
		self.state_and_configuration_mut(id).map(|(state, _)| state)
	}

	pub fn state_and_configuration_mut(&mut self, id: u64) -> Option<(&mut S, &C)> {
		fn find<T, K, C, S>(node: &mut Node<T, K, C, S>, id: u64) -> Option<(&mut S, &C)> {
			if node.id == id {
				return Some((&mut node.state, &node.description.configuration));
			}
			node.children.iter_mut().find_map(|child| find(child, id))
		}
		find(self.root.as_mut()?, id)
	}

	pub fn reconcile<P, J, L: ComponentLifecycle<T, K, C, S, P, J>>(
		&mut self,
		description: ComponentDescription<T, K, C>,
		lifecycle: &mut L,
		runtime: &mut ApplicationRuntime<P, J>,
	) -> Outcome<T, K, C, (), L::InitializationError, L::Fault> {
		if runtime.state() != ApplicationState::Running {
			if let Some(root) = self.root.take() {
				Self::remove_tree(root, lifecycle, runtime);
			}
			runtime.activate();
		}
		let mut remaining = self.max_components;
		let old = self.root.take();
		match self.reconcile_node(old, description, (0, 0), &mut remaining, lifecycle, runtime) {
			Ok(root) => {
				self.root = Some(root);
				Ok(())
			},
			Err(error) => {
				runtime.stop();
				Err(error)
			},
		}
	}

	/// Rebuild only the requested live component and its descendants at a boundary.
	pub fn rebuild<P, J, L: ComponentLifecycle<T, K, C, S, P, J>>(
		&mut self,
		id: u64,
		lifecycle: &mut L,
		runtime: &mut ApplicationRuntime<P, J>,
	) -> Outcome<T, K, C, bool, L::InitializationError, L::Fault> {
		let Some(root) = self.root.take() else {
			return Ok(false);
		};
		let available = self.max_components - Self::node_count(&root);
		let mut root = Some(root);
		let result = self.rebuild_node(&mut root, id, 0, available, lifecycle, runtime);
		self.root = root;
		if result.is_err() {
			self.stop(lifecycle, runtime);
		}

		result
	}

	fn node_count(node: &Node<T, K, C, S>) -> usize {
		1 + node.children.iter().map(Self::node_count).sum::<usize>()
	}

	fn rebuild_node<P, J, L: ComponentLifecycle<T, K, C, S, P, J>>(
		&mut self,
		node: &mut Option<Node<T, K, C, S>>,
		id: u64,
		depth: usize,
		available: usize,
		lifecycle: &mut L,
		runtime: &mut ApplicationRuntime<P, J>,
	) -> Outcome<T, K, C, bool, L::InitializationError, L::Fault> {
		let current = node.as_mut().expect("live node");
		if current.id == id {
			let mut remaining = available + Self::node_count(current) - 1;
			let mut current = node.take().expect("live node");
			let children = core::mem::take(&mut current.children);
			let replacement = self.reconcile_children(
				current,
				children,
				depth,
				&mut remaining,
				lifecycle,
				runtime,
			)?;
			*node = Some(replacement);
			return Ok(true);
		}

		for index in 0..current.children.len() {
			let mut child = Some(current.children.remove(index));
			let result =
				self.rebuild_node(&mut child, id, depth + 1, available, lifecycle, runtime);
			if let Some(child) = child {
				current.children.insert(index, child);
			}
			if result? {
				return Ok(true);
			}
		}

		Ok(false)
	}

	pub fn dispatch_next<P, J, R, L: ComponentLifecycle<T, K, C, S, P, J>>(
		&mut self,
		runtime: &mut ApplicationRuntime<P, J>,
		lifecycle: &mut L,
		execute: impl FnOnce(
			&mut S,
			&C,
			&mut Scheduler<P, J>,
			&mut TimerQueue,
			&mut ObjectStore,
			&mut RebuildRequests,
			&mut InlineEventRegistry,
			Handler,
			Delivery<'_, P>,
			ExecutionLimits,
		) -> Result<R, ExecutionError>,
	) -> Result<Option<R>, ExecutionError> {
		self.dispatch_next_payload(
			runtime,
			lifecycle,
			|state,
			 configuration,
			 scheduler,
			 timers,
			 objects,
			 rebuilds,
			 events,
			 handler,
			 payload,
			 limits| {
				execute(
					state,
					configuration,
					scheduler,
					timers,
					objects,
					rebuilds,
					events,
					handler,
					Delivery::from_payload(payload, handler.access),
					limits,
				)
			},
		)
	}

	pub(crate) fn dispatch_next_payload<P, J, R, L: ComponentLifecycle<T, K, C, S, P, J>>(
		&mut self,
		runtime: &mut ApplicationRuntime<P, J>,
		lifecycle: &mut L,
		execute: impl FnOnce(
			&mut S,
			&C,
			&mut Scheduler<P, J>,
			&mut TimerQueue,
			&mut ObjectStore,
			&mut RebuildRequests,
			&mut InlineEventRegistry,
			Handler,
			&mut Option<P>,
			ExecutionLimits,
		) -> Result<R, ExecutionError>,
	) -> Result<Option<R>, ExecutionError> {
		let result = runtime.dispatch_next_payload(
			|scheduler, timers, objects, rebuilds, events, handler, delivery, limits| {
				let (state, configuration) = self
					.state_and_configuration_mut(handler.component)
					.ok_or(ExecutionError {
						function_index: handler.function,
						offset: 0,
						message: "component instance not found",
					})?;
				execute(
					state,
					configuration,
					scheduler,
					timers,
					objects,
					rebuilds,
					events,
					handler,
					delivery,
					limits,
				)
			},
		);
		if result.is_err()
			&& let Some(root) = self.root.take()
		{
			Self::remove_tree(root, lifecycle, runtime);
		}
		result
	}

	pub fn stop<P, J, L: ComponentLifecycle<T, K, C, S, P, J>>(
		&mut self,
		lifecycle: &mut L,
		runtime: &mut ApplicationRuntime<P, J>,
	) {
		if let Some(root) = self.root.take() {
			Self::remove_tree(root, lifecycle, runtime);
		}
		runtime.stop();
	}

	fn reconcile_node<P, J, L: ComponentLifecycle<T, K, C, S, P, J>>(
		&mut self,
		old: Option<Node<T, K, C, S>>,
		mut description: ComponentDescription<T, K, C>,
		location: (usize, usize),
		remaining: &mut usize,
		lifecycle: &mut L,
		runtime: &mut ApplicationRuntime<P, J>,
	) -> NodeOutcome<T, K, C, S, L::InitializationError, L::Fault> {
		let (position, depth) = location;
		if *remaining == 0 || depth >= self.max_depth {
			if let Some(old) = old {
				Self::remove_tree(old, lifecycle, runtime);
			}
			return Err(ComponentError::LimitExceeded);
		}
		*remaining -= 1;

		let mut previous_children = Vec::new();
		let preserved = if let Some(old) = old {
			if old.description.same_identity(&description) {
				previous_children = old.children;
				if old.description.preserves_instance(&description) {
					let connections = core::mem::take(&mut description.connections);
					let failure_handler = description.failure_handler;
					description = old.description;
					description.connections = connections;
					description.failure_handler = failure_handler;
					Some((old.id, old.state))
				} else {
					runtime.invalidate_component(old.id);
					lifecycle.remove(old.id, Some(old.state));
					None
				}
			} else {
				Self::remove_tree(old, lifecycle, runtime);
				None
			}
		} else {
			None
		};

		let (id, state) = if let Some((id, state)) = preserved {
			if let Err(error) = lifecycle.configure_connections(id, &mut description, runtime) {
				runtime.invalidate_component(id);
				lifecycle.remove(id, Some(state));
				Self::remove_children(previous_children, lifecycle, runtime);
				return Err(ComponentError::Initialization(description, error));
			}

			(id, state)
		} else {
			let id = (u64::from(self.generation) << 32) | u64::from(self.next_id);
			self.next_id = self
				.next_id
				.checked_add(1)
				.expect("component identities exhausted");
			match lifecycle
				.configure_connections(id, &mut description, runtime)
				.and_then(|_| lifecycle.initialize(id, &description, runtime))
			{
				Ok(state) => (id, state),
				Err(error) => {
					runtime.invalidate_component(id);
					lifecycle.remove(id, None);
					Self::remove_children(previous_children, lifecycle, runtime);
					return Err(ComponentError::Initialization(description, error));
				},
			}
		};
		let node = Node {
			id,
			description,
			state,
			position,
			children: Vec::new(),
		};
		self.reconcile_children(
			node,
			previous_children,
			depth,
			remaining,
			lifecycle,
			runtime,
		)
	}

	fn reconcile_children<P, J, L: ComponentLifecycle<T, K, C, S, P, J>>(
		&mut self,
		mut node: Node<T, K, C, S>,
		mut previous_children: Vec<Node<T, K, C, S>>,
		depth: usize,
		remaining: &mut usize,
		lifecycle: &mut L,
		runtime: &mut ApplicationRuntime<P, J>,
	) -> NodeOutcome<T, K, C, S, L::InitializationError, L::Fault> {
		let id = node.id;
		let desired =
			match lifecycle.describe_children(id, &mut node.state, &node.description, runtime) {
				Ok(desired) => desired,
				Err(error) => {
					Self::remove_children(previous_children, lifecycle, runtime);
					Self::remove_tree(node, lifecycle, runtime);
					return Err(ComponentError::Fault(error));
				},
			};

		if desired.iter().enumerate().any(|(i, item)| {
			item.key.as_ref().is_some_and(|key| {
				desired[..i]
					.iter()
					.any(|other| other.key.as_ref() == Some(key))
			})
		}) {
			Self::remove_children(previous_children, lifecycle, runtime);
			Self::remove_tree(node, lifecycle, runtime);
			return Err(ComponentError::DuplicateKey);
		}
		if desired.len() > *remaining {
			Self::remove_children(previous_children, lifecycle, runtime);
			Self::remove_tree(node, lifecycle, runtime);
			return Err(ComponentError::LimitExceeded);
		}
		if node.children.try_reserve_exact(desired.len()).is_err() {
			Self::remove_children(previous_children, lifecycle, runtime);
			Self::remove_tree(node, lifecycle, runtime);
			return Err(ComponentError::OutOfMemory);
		}

		// Release definitely removed siblings before initializing new siblings.
		let mut index = 0;
		while index < previous_children.len() {
			let child = &previous_children[index];
			if desired.iter().enumerate().any(|(position, description)| {
				child.description.same_identity(description)
					&& (description.key.is_some() || child.position == position)
			}) {
				index += 1;
			} else {
				Self::remove_tree(previous_children.remove(index), lifecycle, runtime);
			}
		}

		for (position, description) in desired.into_iter().enumerate() {
			let matching = previous_children.iter().position(|child| {
				child.description.same_identity(&description)
					&& (description.key.is_some() || child.position == position)
			});
			let old = matching.map(|index| previous_children.remove(index));
			match self.reconcile_node(
				old,
				description,
				(position, depth + 1),
				remaining,
				lifecycle,
				runtime,
			) {
				Ok(child) => node.children.push(child),
				Err(ComponentError::Initialization(description, error)) => {
					if let Err(error) = lifecycle.child_failed(
						id,
						&mut node.state,
						&node.description,
						description,
						error,
						runtime,
					) {
						Self::remove_children(previous_children, lifecycle, runtime);
						Self::remove_tree(node, lifecycle, runtime);
						return Err(ComponentError::Fault(error));
					}
				},
				Err(error) => {
					Self::remove_children(previous_children, lifecycle, runtime);
					Self::remove_tree(node, lifecycle, runtime);
					return Err(error);
				},
			}
		}
		Self::remove_children(previous_children, lifecycle, runtime);
		Ok(node)
	}

	fn remove_children<P, J, L: ComponentLifecycle<T, K, C, S, P, J>>(
		children: Vec<Node<T, K, C, S>>,
		lifecycle: &mut L,
		runtime: &mut ApplicationRuntime<P, J>,
	) {
		for child in children {
			Self::remove_tree(child, lifecycle, runtime);
		}
	}

	fn remove_tree<P, J, L: ComponentLifecycle<T, K, C, S, P, J>>(
		node: Node<T, K, C, S>,
		lifecycle: &mut L,
		runtime: &mut ApplicationRuntime<P, J>,
	) {
		Self::remove_children(node.children, lifecycle, runtime);
		runtime.invalidate_component(node.id);
		lifecycle.remove(node.id, Some(node.state));
	}
}
