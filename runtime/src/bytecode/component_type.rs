use crate::ScalarType;
use alloc::vec::Vec;

#[derive(Debug)]
pub struct ComponentType<'a> {
	pub(super) name: &'a str,
	pub(super) code_identity: &'a [u8; 32],
	pub(super) layout_identity: Option<&'a [u8; 32]>,
	pub(super) fields: super::packed_layout::PackedLayout<'a>,
	pub(super) initializers: &'a [u8],
	pub(super) configuration: Option<super::packed_layout::PackedLayout<'a>>,
}

impl<'a> ComponentType<'a> {
	pub fn name(&self) -> &'a str {
		self.name
	}

	pub fn code_identity(&self) -> &'a [u8; 32] {
		self.code_identity
	}

	pub fn layout_identity(&self) -> Option<&'a [u8; 32]> {
		self.layout_identity
	}

	pub(crate) fn compatible_layout(&self, previous: &Self) -> bool {
		self.name == previous.name
			&& self.layout_identity.is_some()
			&& self.layout_identity == previous.layout_identity
			&& self.fields.types == previous.fields.types
			&& self.configuration.map(|layout| layout.types)
				== previous.configuration.map(|layout| layout.types)
	}

	pub fn field_count(&self) -> usize {
		self.fields.len()
	}

	pub fn field_type(&self, index: usize) -> Option<ScalarType> {
		self.fields.type_at(index)
	}

	pub fn state_size(&self) -> usize {
		self.fields.byte_count
	}

	pub fn read_field(&self, state: &[u8], index: usize) -> Result<u64, &'static str> {
		self.fields.read(state, index)
	}

	pub(crate) fn write_field(
		&self,
		state: &mut [u8],
		index: usize,
		bits: u64,
	) -> Result<(), &'static str> {
		self.fields.write(state, index, bits)
	}

	pub fn configuration_count(&self) -> usize {
		self.configuration.map_or(0, |layout| layout.len())
	}

	pub fn configuration_type(&self, index: usize) -> Option<ScalarType> {
		self.configuration?.type_at(index)
	}

	pub fn configuration_size(&self) -> usize {
		self.configuration.map_or(0, |layout| layout.byte_count)
	}

	pub fn read_configuration(
		&self,
		configuration: &[u8],
		index: usize,
	) -> Result<u64, &'static str> {
		self.configuration
			.ok_or("invalid configuration field")?
			.read(configuration, index)
	}

	pub(crate) fn write_configuration(
		&self,
		configuration: &mut [u8],
		index: usize,
		bits: u64,
	) -> Result<(), &'static str> {
		self.configuration
			.ok_or("invalid configuration field")?
			.write(configuration, index, bits)
	}

	pub(crate) fn validate_configuration(&self, configuration: &[u8]) -> bool {
		configuration.len() == self.configuration_size()
			&& (0..self.configuration_count())
				.all(|index| self.read_configuration(configuration, index).is_ok())
	}

	pub fn allocate_state(&self) -> Result<Vec<u8>, &'static str> {
		let mut state = Vec::new();
		state
			.try_reserve_exact(self.state_size())
			.map_err(|_| "out of memory")?;
		state.extend_from_slice(self.initializers);

		Ok(state)
	}
}
