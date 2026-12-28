use super::PayloadAccess;

#[derive(Clone, Copy, Debug, Eq, PartialEq)]
pub struct Handler {
	pub component: u64,
	pub function: usize,
	pub rank: i32,
	pub access: PayloadAccess,
}
