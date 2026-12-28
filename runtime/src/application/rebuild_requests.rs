use alloc::{collections::TryReserveError, vec::Vec};

/// One pending rebuild per live component. Requests are processed between callbacks.
pub struct RebuildRequests {
	owners: Vec<u64>,
	limit: usize,
}

impl RebuildRequests {
	pub(crate) fn new(limit: usize) -> Result<Self, TryReserveError> {
		let mut owners = Vec::new();
		owners.try_reserve_exact(limit)?;
		Ok(Self { owners, limit })
	}

	pub fn request(&mut self, owner: u64) -> Result<(), &'static str> {
		if self.owners.contains(&owner) {
			return Ok(());
		}
		if self.owners.len() == self.limit {
			return Err("component rebuild limit exceeded");
		}
		self.owners.push(owner);
		Ok(())
	}

	pub(crate) fn pending(&self) -> bool {
		!self.owners.is_empty()
	}

	pub(crate) fn next(&mut self) -> Option<u64> {
		self.pending().then(|| self.owners.remove(0))
	}

	pub(crate) fn cancel(&mut self, owner: u64) {
		self.owners.retain(|&pending| pending != owner);
	}

	pub(crate) fn clear(&mut self) {
		self.owners.clear();
	}
}
