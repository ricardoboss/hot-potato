use crate::scheduler::Handler;

#[derive(Clone, Copy, Debug, Eq, PartialEq)]
pub struct ComponentConnection {
	pub event: u16,
	pub handler: Handler,
}

impl ComponentConnection {
	pub(crate) const INITIALIZATION_FAILURE: u16 = u16::MAX;
}
