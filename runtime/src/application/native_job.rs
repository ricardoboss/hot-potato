use crate::{
	NativeBinding, ScalarType,
	scheduler::{AdmissionError, Rejected},
};
use alloc::vec::Vec;

/// A blocking native call owns its arguments and result storage before admission.
/// No application state, callback index, or bytecode reference crosses the worker boundary.
#[derive(Debug)]
pub struct NativeJob {
	binding: &'static NativeBinding,
	arguments: Vec<u64>,
	results: Vec<u64>,
}

impl NativeJob {
	pub fn prepare(
		binding: &'static NativeBinding,
		arguments: Vec<u64>,
		max_words: usize,
	) -> Result<Self, Rejected<Vec<u64>>> {
		let copyable = |ty: ScalarType| ty.is_integer() || ty == ScalarType::Bool;
		if binding.contextual
			|| binding.effects & 8 != 0
			|| arguments.len() != binding.parameters.len()
			|| arguments.len() > max_words
			|| binding.return_layout.len() > max_words
			|| arguments
				.iter()
				.zip(binding.parameters)
				.any(|(&bits, &ty)| !copyable(ty) || !ty.valid_bits(bits))
			|| binding.return_layout.iter().any(|&ty| !copyable(ty))
		{
			return Err(Rejected {
				reason: AdmissionError::InvalidReservation,
				payload: arguments,
			});
		}
		let mut results = Vec::new();
		if results
			.try_reserve_exact(binding.return_layout.len())
			.is_err()
		{
			return Err(Rejected {
				reason: AdmissionError::OutOfMemory,
				payload: arguments,
			});
		}
		results.resize(binding.return_layout.len(), 0);
		Ok(Self {
			binding,
			arguments,
			results,
		})
	}

	pub(super) fn fits(&self, max_words: usize) -> bool {
		self.arguments.len() <= max_words && self.results.len() <= max_words
	}

	pub fn return_layout(&self) -> &'static [ScalarType] {
		self.binding.return_layout
	}

	pub fn execute(mut self) -> Result<Vec<u64>, &'static str> {
		(self.binding.invoke)(None, &self.arguments, &mut self.results)?;
		if self
			.results
			.iter()
			.zip(self.binding.return_layout)
			.any(|(&bits, &ty)| !ty.valid_bits(bits))
		{
			return Err("invalid native job return value");
		}
		Ok(self.results)
	}
}
