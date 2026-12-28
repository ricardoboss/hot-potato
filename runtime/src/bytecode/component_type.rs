use crate::ScalarType;
use alloc::vec::Vec;

#[derive(Debug)]
pub struct ComponentType<'a> {
	pub(super) name: &'a str,
	pub(super) code_identity: &'a [u8; 32],
	pub(super) fields: super::packed_layout::PackedLayout<'a>,
	pub(super) initializers: &'a [u8],
}

impl<'a> ComponentType<'a> {
	pub fn name(&self) -> &'a str {
		self.name
	}

	pub fn code_identity(&self) -> &'a [u8; 32] {
		self.code_identity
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

	pub fn allocate_state(&self) -> Result<Vec<u8>, &'static str> {
		let mut state = Vec::new();
		state
			.try_reserve_exact(self.state_size())
			.map_err(|_| "out of memory")?;
		state.extend_from_slice(self.initializers);

		Ok(state)
	}
}
