use crate::{
	ExecutionError, ExecutionLimits,
	memory::ObjectStore,
	scheduler::{Delivery, Handler, Scheduler, TimerQueue},
};
use alloc::{collections::TryReserveError, vec::Vec};

use super::{
	ApplicationRuntime, ApplicationState, ComponentDescription, ComponentError, ComponentInstance,
	ComponentLifecycle, InlineEventRegistry, RebuildRequests,
	reconciliation_frame::ReconciliationFrame,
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
type PreparedNode<T, K, C, S> = (Node<T, K, C, S>, Vec<Node<T, K, C, S>>);
type PreparedNodeOutcome<T, K, C, S, E, F> = Outcome<T, K, C, PreparedNode<T, K, C, S>, E, F>;
type FrameOutcome<T, K, C, S, E, F> = Outcome<T, K, C, ReconciliationFrame<T, K, C, S>, E, F>;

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
		let Some(root) = self.root.as_ref() else {
			return Ok(false);
		};
		let path = match Self::path_to(root, id, self.max_depth) {
			Ok(Some(path)) => path,
			Ok(None) => return Ok(false),
			Err(_) => {
				self.stop(lifecycle, runtime);
				return Err(ComponentError::OutOfMemory);
			},
		};
		let available = self.max_components - Self::node_count(root);
		let mut root = self.root.take();
		let result = self.rebuild_at_path(&mut root, &path, available, lifecycle, runtime);
		self.root = root;
		if result.is_err() {
			self.stop(lifecycle, runtime);
		}

		result.map(|()| true)
	}

	fn node_count(node: &Node<T, K, C, S>) -> usize {
		1 + node.children.iter().map(Self::node_count).sum::<usize>()
	}

	/// Find the target before invoking its lifecycle, so ancestor search frames
	/// are never alive during application execution.
	fn path_to(
		root: &Node<T, K, C, S>,
		id: u64,
		max_depth: usize,
	) -> Result<Option<Vec<usize>>, TryReserveError> {
		let mut path = Vec::new();
		let mut pending = Vec::new();
		path.try_reserve_exact(max_depth)?;
		pending.try_reserve_exact(max_depth)?;
		pending.push((root, 0));
		while let Some((node, next_child)) = pending.last_mut() {
			let node = *node;
			if node.id == id {
				return Ok(Some(path));
			}
			let index = *next_child;
			if let Some(child) = node.children.get(index) {
				*next_child += 1;
				path.push(index);
				pending.push((child, 0));
			} else {
				pending.pop();
				path.pop();
			}
		}

		Ok(None)
	}

	fn rebuild_at_path<P, J, L: ComponentLifecycle<T, K, C, S, P, J>>(
		&mut self,
		root: &mut Option<Node<T, K, C, S>>,
		path: &[usize],
		available: usize,
		lifecycle: &mut L,
		runtime: &mut ApplicationRuntime<P, J>,
	) -> Outcome<T, K, C, (), L::InitializationError, L::Fault> {
		if let Some((&index, ancestors)) = path.split_last() {
			let mut parent = root.as_mut().expect("live root");
			for &ancestor in ancestors {
				parent = &mut parent.children[ancestor];
			}
			let current = parent.children.remove(index);
			let replacement =
				self.rebuild_subtree(current, path.len(), available, lifecycle, runtime)?;
			parent.children.insert(index, replacement);
		} else {
			let current = root.take().expect("live root");
			*root = Some(self.rebuild_subtree(current, 0, available, lifecycle, runtime)?);
		}

		Ok(())
	}

	fn rebuild_subtree<P, J, L: ComponentLifecycle<T, K, C, S, P, J>>(
		&mut self,
		mut node: Node<T, K, C, S>,
		depth: usize,
		available: usize,
		lifecycle: &mut L,
		runtime: &mut ApplicationRuntime<P, J>,
	) -> NodeOutcome<T, K, C, S, L::InitializationError, L::Fault> {
		let mut remaining = available + Self::node_count(&node) - 1;
		let children = core::mem::take(&mut node.children);
		let frame =
			Self::prepare_children(node, children, depth, &mut remaining, lifecycle, runtime)?;
		self.reconcile_frames(frame, &mut remaining, lifecycle, runtime)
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
		description: ComponentDescription<T, K, C>,
		location: (usize, usize),
		remaining: &mut usize,
		lifecycle: &mut L,
		runtime: &mut ApplicationRuntime<P, J>,
	) -> NodeOutcome<T, K, C, S, L::InitializationError, L::Fault> {
		let (node, previous_children) =
			self.prepare_node(old, description, location, remaining, lifecycle, runtime)?;
		let frame = Self::prepare_children(
			node,
			previous_children,
			location.1,
			remaining,
			lifecycle,
			runtime,
		)?;
		self.reconcile_frames(frame, remaining, lifecycle, runtime)
	}

	fn prepare_node<P, J, L: ComponentLifecycle<T, K, C, S, P, J>>(
		&mut self,
		old: Option<Node<T, K, C, S>>,
		mut description: ComponentDescription<T, K, C>,
		location: (usize, usize),
		remaining: &mut usize,
		lifecycle: &mut L,
		runtime: &mut ApplicationRuntime<P, J>,
	) -> PreparedNodeOutcome<T, K, C, S, L::InitializationError, L::Fault> {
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
		Ok((node, previous_children))
	}

	fn prepare_children<P, J, L: ComponentLifecycle<T, K, C, S, P, J>>(
		mut node: Node<T, K, C, S>,
		mut previous_children: Vec<Node<T, K, C, S>>,
		depth: usize,
		remaining: &mut usize,
		lifecycle: &mut L,
		runtime: &mut ApplicationRuntime<P, J>,
	) -> FrameOutcome<T, K, C, S, L::InitializationError, L::Fault> {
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

		Ok(ReconciliationFrame {
			node,
			previous_children,
			desired: desired.into_iter().enumerate(),
			depth,
		})
	}

	/// A bounded work stack replaces recursive reconciliation. Parent nodes
	/// remain suspended on the heap while their children execute lifecycle code.
	fn reconcile_frames<P, J, L: ComponentLifecycle<T, K, C, S, P, J>>(
		&mut self,
		frame: ReconciliationFrame<T, K, C, S>,
		remaining: &mut usize,
		lifecycle: &mut L,
		runtime: &mut ApplicationRuntime<P, J>,
	) -> NodeOutcome<T, K, C, S, L::InitializationError, L::Fault> {
		let mut frames = Vec::new();
		if frames
			.try_reserve_exact(self.max_depth - frame.depth)
			.is_err()
		{
			Self::remove_children(frame.previous_children, lifecycle, runtime);
			Self::remove_tree(frame.node, lifecycle, runtime);
			return Err(ComponentError::OutOfMemory);
		}
		frames.push(frame);
		loop {
			let parent = frames.last_mut().expect("pending component");
			let Some((position, description)) = parent.desired.next() else {
				let completed = frames.pop().expect("completed component");
				Self::remove_children(completed.previous_children, lifecycle, runtime);
				if let Some(parent) = frames.last_mut() {
					parent.node.children.push(completed.node);
					continue;
				}

				return Ok(completed.node);
			};
			let matching = parent.previous_children.iter().position(|child| {
				child.description.same_identity(&description)
					&& (description.key.is_some() || child.position == position)
			});
			let old = matching.map(|index| parent.previous_children.remove(index));
			let depth = parent.depth + 1;
			let result = self
				.prepare_node(
					old,
					description,
					(position, depth),
					remaining,
					lifecycle,
					runtime,
				)
				.and_then(|(node, previous_children)| {
					Self::prepare_children(
						node,
						previous_children,
						depth,
						remaining,
						lifecycle,
						runtime,
					)
				});
			match result {
				Ok(child) => frames.push(child),
				Err(ComponentError::Initialization(description, error)) => {
					if let Err(error) = lifecycle.child_failed(
						parent.node.id,
						&mut parent.node.state,
						&parent.node.description,
						description,
						error,
						runtime,
					) {
						Self::remove_frames(frames, lifecycle, runtime);
						return Err(ComponentError::Fault(error));
					}
				},
				Err(error) => {
					Self::remove_frames(frames, lifecycle, runtime);
					return Err(error);
				},
			}
		}
	}

	fn remove_frames<P, J, L: ComponentLifecycle<T, K, C, S, P, J>>(
		mut frames: Vec<ReconciliationFrame<T, K, C, S>>,
		lifecycle: &mut L,
		runtime: &mut ApplicationRuntime<P, J>,
	) {
		while let Some(frame) = frames.pop() {
			Self::remove_children(frame.previous_children, lifecycle, runtime);
			Self::remove_tree(frame.node, lifecycle, runtime);
		}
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
		mut node: Node<T, K, C, S>,
		lifecycle: &mut L,
		runtime: &mut ApplicationRuntime<P, J>,
	) {
		// Post-order, first-to-last removal, without allocating during fault cleanup.
		while !node.children.is_empty() {
			let mut parent = &mut node;
			while parent
				.children
				.first()
				.is_some_and(|child| !child.children.is_empty())
			{
				parent = &mut parent.children[0];
			}
			let leaf = parent.children.remove(0);
			runtime.invalidate_component(leaf.id);
			lifecycle.remove(leaf.id, Some(leaf.state));
		}
		runtime.invalidate_component(node.id);
		lifecycle.remove(node.id, Some(node.state));
	}
}
