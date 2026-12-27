use log::{Level, LevelFilter, Log, Metadata, Record};
use std::sync::atomic::{AtomicBool, Ordering};

pub(crate) static WARNINGS: Warnings = Warnings(AtomicBool::new(false));

pub(crate) struct Warnings(AtomicBool);

impl Warnings {
	pub(crate) fn install(&self) -> anyhow::Result<()> {
		log::set_logger(&WARNINGS).map_err(|error| anyhow::anyhow!("{error}"))?;
		log::set_max_level(LevelFilter::Warn);

		Ok(())
	}

	pub(crate) fn occurred(&self) -> bool {
		self.0.load(Ordering::Relaxed)
	}
}

impl Log for Warnings {
	fn enabled(&self, metadata: &Metadata<'_>) -> bool {
		metadata.level() <= Level::Warn
	}

	fn log(&self, record: &Record<'_>) {
		if self.enabled(record.metadata()) {
			self.0.store(true, Ordering::Relaxed);
			eprintln!("{}: {}", record.level(), record.args());
		}
	}

	fn flush(&self) {}
}
