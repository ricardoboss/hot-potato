use crate::NativeBinding;

#[derive(Clone, Copy, Debug)]
pub(crate) struct NativeRegistry {
	core: &'static [NativeBinding],
	target: &'static [NativeBinding],
}

impl Default for NativeRegistry {
	fn default() -> Self {
		Self::from_bindings(crate::generated_bindings::BINDINGS)
	}
}

impl NativeRegistry {
	pub(crate) const fn from_bindings(bindings: &'static [NativeBinding]) -> Self {
		Self {
			core: bindings,
			target: &[],
		}
	}

	pub(crate) fn with_target(target: &'static [NativeBinding]) -> Result<Self, &'static str> {
		let core = crate::generated_bindings::BINDINGS;
		for (index, binding) in target.iter().enumerate() {
			if core
				.iter()
				.chain(&target[..index])
				.any(|other| other.name == binding.name)
			{
				return Err("duplicate native binding name");
			}
		}

		Ok(Self { core, target })
	}

	pub(crate) fn iter(self) -> impl Iterator<Item = &'static NativeBinding> {
		self.core.iter().chain(self.target)
	}
}
