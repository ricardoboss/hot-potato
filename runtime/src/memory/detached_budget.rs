use core::sync::atomic::{AtomicUsize, Ordering};

#[derive(Debug, Default)]
pub(super) struct DetachedBudget {
	objects: AtomicUsize,
	bytes: AtomicUsize,
}

impl DetachedBudget {
	pub(super) fn charge(&self, bytes: usize) {
		self.objects.fetch_add(1, Ordering::Relaxed);
		self.bytes.fetch_add(bytes, Ordering::Relaxed);
	}

	pub(super) fn release(&self, bytes: usize) {
		self.bytes.fetch_sub(bytes, Ordering::Release);
		self.objects.fetch_sub(1, Ordering::Release);
	}

	pub(super) fn objects(&self) -> usize {
		self.objects.load(Ordering::Acquire)
	}

	pub(super) fn bytes(&self) -> usize {
		self.bytes.load(Ordering::Acquire)
	}
}
