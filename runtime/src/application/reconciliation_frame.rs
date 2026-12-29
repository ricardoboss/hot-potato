use alloc::vec::{IntoIter, Vec};
use core::iter::Enumerate;

use super::{ComponentDescription, ComponentInstance};

/// A suspended parent; only the current node executes lifecycle code.
pub(super) struct ReconciliationFrame<T, K, C, S> {
	pub(super) node: ComponentInstance<T, K, C, S>,
	pub(super) previous_children: Vec<ComponentInstance<T, K, C, S>>,
	pub(super) desired: Option<Enumerate<IntoIter<ComponentDescription<T, K, C>>>>,
	pub(super) depth: usize,
}
