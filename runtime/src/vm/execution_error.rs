#[derive(Clone, Copy, Debug, Eq, PartialEq)]
pub struct ExecutionError {
	pub function_index: usize,
	pub offset: usize,
	pub message: &'static str,
}
