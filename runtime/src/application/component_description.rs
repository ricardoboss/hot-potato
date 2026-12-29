use alloc::vec::Vec;

use super::ComponentConnection;

/// Immutable configuration and stable identities, separate from a live instance.
#[derive(Clone, Debug, Eq, PartialEq)]
pub struct ComponentDescription<T, K, C> {
	pub component_type: T,
	pub key: Option<K>,
	pub configuration: C,
	pub connections: Vec<ComponentConnection>,
	pub failure_handler: Option<crate::scheduler::Handler>,
	pub code_identity: [u8; 32],
}

impl<T: Eq, K: Eq, C: Eq> ComponentDescription<T, K, C> {
	pub(super) fn same_identity(&self, other: &Self) -> bool {
		self.component_type == other.component_type && self.key == other.key
	}

	pub fn preserves_instance(&self, other: &Self) -> bool {
		self.same_identity(other)
			&& self.configuration == other.configuration
			&& self.code_identity == other.code_identity
	}
}
