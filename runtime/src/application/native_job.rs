use crate::{
	NativeBinding, NativeInvoke, ScalarType,
	memory::OwnedObjectAllocator,
	scheduler::{AdmissionError, Rejected},
};
use alloc::vec::Vec;

use super::{NativeJobContext, NativeJobResult, OwnedPayload};

/// A blocking call owns its request and result storage before admission.
#[derive(Debug)]
pub struct NativeJob {
	binding: &'static NativeBinding,
	request: OwnedPayload,
	result: OwnedPayload,
	allocator: Option<OwnedObjectAllocator>,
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
			|| binding.job_only()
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

		let result = match OwnedPayload::result(binding.return_layout) {
			Ok(result) => result,
			Err(_) => {
				return Err(Rejected {
					reason: AdmissionError::OutOfMemory,
					payload: arguments,
				});
			},
		};

		Ok(Self {
			binding,
			request: OwnedPayload::inline(arguments),
			result,
			allocator: None,
		})
	}

	pub(crate) fn prepare_owned(
		binding: &'static NativeBinding,
		request: OwnedPayload,
		allocator: OwnedObjectAllocator,
		max_words: usize,
	) -> Result<Self, Rejected<OwnedPayload>> {
		if !binding.job_only()
			|| binding.contextual
			|| binding.effects & 8 != 0
			|| request.words().len() != binding.parameters.len()
			|| request.words().len() > max_words
			|| binding.return_layout.len() > max_words
		{
			return Err(Rejected {
				reason: AdmissionError::InvalidReservation,
				payload: request,
			});
		}

		let result = match OwnedPayload::result(binding.return_layout) {
			Ok(result) => result,
			Err(_) => {
				return Err(Rejected {
					reason: AdmissionError::OutOfMemory,
					payload: request,
				});
			},
		};

		Ok(Self {
			binding,
			request,
			result,
			allocator: Some(allocator),
		})
	}

	pub(crate) fn recover_request(self) -> OwnedPayload {
		self.request
	}

	pub(super) fn fits(&self, max_words: usize) -> bool {
		self.request.words().len() <= max_words && self.result.words().len() <= max_words
	}

	pub(super) fn uses_object_budget(&self) -> bool {
		self.allocator.is_some()
	}

	pub fn return_layout(&self) -> &'static [ScalarType] {
		self.binding.return_layout
	}

	pub fn execute(mut self) -> Result<NativeJobResult, &'static str> {
		match self.binding.invoke {
			NativeInvoke::Direct(invoke) => {
				invoke(None, self.request.words(), self.result.words_mut())?
			},
			NativeInvoke::Value(_, _) => return Err("nonblocking binding cannot be scheduled"),
			NativeInvoke::Job(invoke) => invoke(&mut NativeJobContext {
				request: &mut self.request,
				result: &mut self.result,
				request_layout: self.binding.parameters,
				result_layout: self.binding.return_layout,
				allocator: self
					.allocator
					.as_ref()
					.ok_or("missing job allocation budget")?,
			})?,
		}

		self.result.validate_result(self.binding.return_layout)?;
		if self
			.binding
			.return_layout
			.iter()
			.any(|ty| ty.is_owned_handle_slot())
		{
			Ok(NativeJobResult::Owned(self.result))
		} else {
			Ok(NativeJobResult::Inline(self.result.into_words()))
		}
	}
}
