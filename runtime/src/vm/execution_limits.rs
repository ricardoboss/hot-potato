#[derive(Clone, Copy, Debug)]
pub struct ExecutionLimits {
	pub instructions: usize,
	pub call_depth: usize,
	pub stack_values: usize,
	pub local_values: usize,
}

impl Default for ExecutionLimits {
	fn default() -> Self {
		Self {
			instructions: 1_000_000,
			call_depth: 64,
			stack_values: 1024,
			local_values: 4096,
		}
	}
}
