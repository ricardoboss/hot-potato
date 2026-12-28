use core::sync::atomic::{AtomicUsize, Ordering};

use super::ObjectStoreError;

#[derive(Debug)]
pub(super) struct SharedBudget {
	object_limit: usize,
	byte_limit: usize,
	objects: AtomicUsize,
	bytes: AtomicUsize,
}

impl SharedBudget {
	pub(super) fn new(
		object_limit: usize,
		byte_limit: usize,
		objects: usize,
		bytes: usize,
	) -> Self {
		Self {
			object_limit,
			byte_limit,
			objects: AtomicUsize::new(objects),
			bytes: AtomicUsize::new(bytes),
		}
	}

	pub(super) fn reserve(&self, objects: usize, bytes: usize) -> Result<(), ObjectStoreError> {
		self.objects
			.try_update(Ordering::AcqRel, Ordering::Acquire, |current| {
				current
					.checked_add(objects)
					.filter(|&total| total <= self.object_limit)
			})
			.map_err(|_| ObjectStoreError::ObjectLimit)?;
		if self
			.bytes
			.try_update(Ordering::AcqRel, Ordering::Acquire, |current| {
				current
					.checked_add(bytes)
					.filter(|&total| total <= self.byte_limit)
			})
			.is_err()
		{
			self.objects.fetch_sub(objects, Ordering::Release);
			return Err(ObjectStoreError::ByteLimit);
		}

		Ok(())
	}

	pub(super) fn release(&self, objects: usize, bytes: usize) {
		self.bytes.fetch_sub(bytes, Ordering::Release);
		self.objects.fetch_sub(objects, Ordering::Release);
	}

	pub(super) fn objects(&self) -> usize {
		self.objects.load(Ordering::Acquire)
	}

	pub(super) fn bytes(&self) -> usize {
		self.bytes.load(Ordering::Acquire)
	}
}
