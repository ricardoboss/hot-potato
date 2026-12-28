use alloc::vec::Vec;

use super::ComponentDescription;

pub struct ComponentInstance<T, K, C, S> {
	pub id: u64,
	pub description: ComponentDescription<T, K, C>,
	pub state: S,
	pub(super) position: usize,
	pub(super) children: Vec<Self>,
}

impl<T, K, C, S> ComponentInstance<T, K, C, S> {
	pub fn children(&self) -> &[Self] {
		&self.children
	}
}
