use core::sync::atomic::{AtomicU32, Ordering};

use super::ObjectStoreError;

static NEXT_GENERATION: AtomicU32 = AtomicU32::new(1);

#[derive(Clone, Copy, Debug, Eq, PartialEq)]
pub struct ObjectHandle {
	index: u32,
	generation: u32,
}

impl ObjectHandle {
	pub(super) fn allocate(index: usize) -> Result<Self, ObjectStoreError> {
		let index = u32::try_from(index).map_err(|_| ObjectStoreError::ObjectLimit)?;
		let mut generation = NEXT_GENERATION.load(Ordering::Relaxed);
		loop {
			let next = generation
				.checked_add(1)
				.ok_or(ObjectStoreError::HandleExhausted)?;
			match NEXT_GENERATION.compare_exchange_weak(
				generation,
				next,
				Ordering::Relaxed,
				Ordering::Relaxed,
			) {
				Ok(_) => return Ok(Self { index, generation }),
				Err(actual) => generation = actual,
			}
		}
	}

	pub fn from_bits(bits: u64) -> Self {
		Self {
			index: bits as u32,
			generation: (bits >> 32) as u32,
		}
	}

	pub fn bits(self) -> u64 {
		(u64::from(self.generation) << 32) | u64::from(self.index)
	}

	pub(super) fn index(self) -> usize {
		self.index as usize
	}
}
