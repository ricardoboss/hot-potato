use crate::ExecutionError;

#[derive(Clone, Copy, Debug, Eq, PartialEq)]
pub enum ApplicationState {
	Stopped,
	Running,
	Faulted(ExecutionError),
}
