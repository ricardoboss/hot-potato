use espflash::target::ProgressCallbacks;

#[derive(Default)]
pub(crate) struct Progress {
	total: usize,
	last_percent: usize,
}

impl ProgressCallbacks for Progress {
	fn init(&mut self, address: u32, total: usize) {
		self.total = total;
		self.last_percent = 0;
		eprintln!("Writing segment at 0x{address:08X} ({total} blocks)...");
	}

	fn update(&mut self, current: usize) {
		if self.total == 0 {
			return;
		}

		let percent = current.saturating_mul(100) / self.total;

		if percent >= self.last_percent + 10 || percent == 100 {
			self.last_percent = percent;
			eprintln!("  {percent}% ({current}/{})", self.total);
		}
	}

	fn verifying(&mut self) {
		eprintln!("  Verifying checksum...");
	}

	fn finish(&mut self, skipped: bool) {
		if skipped {
			eprintln!("  Already up to date.");
		} else {
			eprintln!("  Verified.");
		}
	}
}
