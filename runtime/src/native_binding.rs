use crate::ScalarType;

#[derive(Clone, Copy, Debug)]
pub struct NativeBinding {
	pub name: &'static str,
	pub parameters: &'static [ScalarType],
	pub return_type: ScalarType,
	pub effects: u8,
	pub invoke: fn(&[u64]) -> Result<Option<u64>, &'static str>,
}

impl NativeBinding {
	pub(crate) fn matches(
		&self,
		name: &str,
		parameters: &[u8],
		return_type: ScalarType,
		effects: u8,
	) -> bool {
		self.name == name
			&& self.return_type == return_type
			&& self.effects == effects
			&& parameters.len() == self.parameters.len()
			&& parameters
				.iter()
				.zip(self.parameters)
				.all(|(&actual, &expected)| ScalarType::try_from(actual) == Ok(expected))
	}
}
