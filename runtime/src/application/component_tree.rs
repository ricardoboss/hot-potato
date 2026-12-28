use alloc::vec::Vec;

use super::{ComponentDescription, ComponentError, ComponentInstance, ComponentLifecycle};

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

	pub fn state_mut(&mut self, id: u64) -> Option<&mut S> {
		fn find<T, K, C, S>(node: &mut Node<T, K, C, S>, id: u64) -> Option<&mut S> {
			if node.id == id {
				return Some(&mut node.state);
			}
			node.children.iter_mut().find_map(|child| find(child, id))
		}
		find(self.root.as_mut()?, id)
	}

	pub fn reconcile<L: ComponentLifecycle<T, K, C, S>>(
		&mut self,
		description: ComponentDescription<T, K, C>,
		lifecycle: &mut L,
	) -> Outcome<T, K, C, (), L::InitializationError, L::Fault> {
		let mut remaining = self.max_components;
		let old = self.root.take();
		self.root = Some(self.reconcile_node(old, description, 0, 0, &mut remaining, lifecycle)?);
		Ok(())
	}

	pub fn stop<L: ComponentLifecycle<T, K, C, S>>(&mut self, lifecycle: &mut L) {
		if let Some(root) = self.root.take() {
			Self::remove_tree(root, lifecycle);
		}
	}

	fn reconcile_node<L: ComponentLifecycle<T, K, C, S>>(
		&mut self,
		old: Option<Node<T, K, C, S>>,
		description: ComponentDescription<T, K, C>,
		position: usize,
		depth: usize,
		remaining: &mut usize,
		lifecycle: &mut L,
	) -> NodeOutcome<T, K, C, S, L::InitializationError, L::Fault> {
		if *remaining == 0 || depth >= self.max_depth {
			if let Some(old) = old {
				Self::remove_tree(old, lifecycle);
			}
			return Err(ComponentError::LimitExceeded);
		}
		*remaining -= 1;

		let mut previous_children = Vec::new();
		let preserved = if let Some(old) = old {
			if old.description.same_identity(&description) {
				previous_children = old.children;
				if old.description.preserves_instance(&description) {
					Some((old.id, old.state))
				} else {
					lifecycle.remove(old.id, Some(old.state));
					None
				}
			} else {
				Self::remove_tree(old, lifecycle);
				None
			}
		} else {
			None
		};

		let (id, state) = if let Some(preserved) = preserved {
			preserved
		} else {
			let id = (u64::from(self.generation) << 32) | u64::from(self.next_id);
			self.next_id = self
				.next_id
				.checked_add(1)
				.expect("component identities exhausted");
			match lifecycle.initialize(id, &description) {
				Ok(state) => (id, state),
				Err(error) => {
					lifecycle.remove(id, None);
					Self::remove_children(previous_children, lifecycle);
					return Err(ComponentError::Initialization(description, error));
				},
			}
		};
		let mut node = Node {
			id,
			description,
			state,
			position,
			children: Vec::new(),
		};
		let desired = match lifecycle.describe_children(id, &node.state, &node.description) {
			Ok(desired) => desired,
			Err(error) => {
				Self::remove_children(previous_children, lifecycle);
				Self::remove_tree(node, lifecycle);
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
			Self::remove_children(previous_children, lifecycle);
			Self::remove_tree(node, lifecycle);
			return Err(ComponentError::DuplicateKey);
		}
		if desired.len() > *remaining {
			Self::remove_children(previous_children, lifecycle);
			Self::remove_tree(node, lifecycle);
			return Err(ComponentError::LimitExceeded);
		}
		if node.children.try_reserve_exact(desired.len()).is_err() {
			Self::remove_children(previous_children, lifecycle);
			Self::remove_tree(node, lifecycle);
			return Err(ComponentError::OutOfMemory);
		}

		for (position, description) in desired.into_iter().enumerate() {
			let matching = previous_children.iter().position(|child| {
				child.description.same_identity(&description)
					&& (description.key.is_some() || child.position == position)
			});
			let old = matching.map(|index| previous_children.remove(index));
			match self.reconcile_node(old, description, position, depth + 1, remaining, lifecycle) {
				Ok(child) => node.children.push(child),
				Err(ComponentError::Initialization(description, error)) => {
					lifecycle.child_failed(id, description, error)
				},
				Err(error) => {
					Self::remove_children(previous_children, lifecycle);
					Self::remove_tree(node, lifecycle);
					return Err(error);
				},
			}
		}
		Self::remove_children(previous_children, lifecycle);
		Ok(node)
	}

	fn remove_children<L: ComponentLifecycle<T, K, C, S>>(
		children: Vec<Node<T, K, C, S>>,
		lifecycle: &mut L,
	) {
		for child in children {
			Self::remove_tree(child, lifecycle);
		}
	}

	fn remove_tree<L: ComponentLifecycle<T, K, C, S>>(node: Node<T, K, C, S>, lifecycle: &mut L) {
		Self::remove_children(node.children, lifecycle);
		lifecycle.remove(node.id, Some(node.state));
	}
}
