use crate::ScalarType;
use alloc::vec::Vec;

#[derive(Debug)]
pub struct ComponentType<'a> {
	pub(super) name: &'a str,
	pub(super) code_identity: &'a [u8; 32],
	pub(super) fields: &'a [u8],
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
		self.fields
			.get(index)
			.and_then(|&ty| ScalarType::try_from(ty).ok())
	}

	pub fn allocate_state(&self) -> Result<Vec<u64>, &'static str> {
		let mut state = Vec::new();
		state
			.try_reserve_exact(self.field_count())
			.map_err(|_| "out of memory")?;
		for bytes in self.initializers.as_chunks::<8>().0 {
			state.push(u64::from_le_bytes(*bytes));
		}
		Ok(state)
	}
}
