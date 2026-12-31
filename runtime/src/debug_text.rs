use alloc::string::String;
use core::fmt::{self, Write};

pub(crate) struct DebugText(String);

impl DebugText {
	pub(crate) fn new() -> Self {
		Self(String::new())
	}

	pub(crate) fn finish(self) -> String {
		self.0
	}
}

impl Write for DebugText {
	fn write_str(&mut self, value: &str) -> fmt::Result {
		if value.len() > crate::deployment::MAX_PAYLOAD.saturating_sub(self.0.len()) {
			return Err(fmt::Error);
		}

		self.0.try_reserve(value.len()).map_err(|_| fmt::Error)?;
		self.0.push_str(value);

		Ok(())
	}
}
