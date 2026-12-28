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
	pub(crate) fn matches(
		&self,
		name: &str,
		parameters: &[u8],
		return_layout: ValueLayout<'_>,
		effects: u8,
		contextual: bool,
	) -> bool {
		self.name == name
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
