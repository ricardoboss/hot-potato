use crate::application::ComponentConnection;
use alloc::vec::Vec;

/// The owned immutable result of evaluating a component description.
pub(crate) struct VmDescription {
	pub component: usize,
	pub configuration: Vec<u8>,
	pub key: Option<Vec<u8>>,
	pub connections: Vec<ComponentConnection>,
	pub failure_handler: Option<crate::scheduler::Handler>,
}
