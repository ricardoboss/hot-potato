use crate::{NativeInvoke, ScalarType, ValueLayout};

#[derive(Clone, Copy, Debug)]
pub struct NativeBinding {
	pub name: &'static str,
	pub parameters: &'static [ScalarType],
	pub return_layout: &'static [ScalarType],
	pub contextual: bool,
	pub effects: u8,
	pub invoke: NativeInvoke,
}

impl NativeBinding {
	pub fn job_only(&self) -> bool {
		matches!(self.invoke, NativeInvoke::Job(_))
	}

	pub(crate) fn matches(
		&self,
		name: &str,
		parameters: &[u8],
		return_layout: ValueLayout<'_>,
		effects: u8,
		contextual: bool,
	) -> bool {
		let owned = self
			.parameters
			.iter()
			.chain(self.return_layout)
			.any(|ty| ty.is_owned_handle_slot());
		owned == self.job_only()
			&& (!owned || (!self.contextual && self.effects & 8 == 0))
			&& self.name == name
			&& return_layout.words().eq(self.return_layout.iter().copied())
			&& self.contextual == contextual
			&& self.effects == effects
			&& parameters.len() == self.parameters.len()
			&& parameters
				.iter()
				.zip(self.parameters)
				.all(|(&actual, &expected)| ScalarType::try_from(actual) == Ok(expected))
	}
}
