use crate::scheduler::Handler;

#[derive(Clone, Copy, Debug, Eq, PartialEq)]
pub struct ComponentConnection {
	pub event: u16,
	pub handler: Handler,
}
