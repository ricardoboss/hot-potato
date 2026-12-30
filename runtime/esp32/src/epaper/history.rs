use crate::epaper::{error::DisplayError, raster::FRAME_BYTES, refresh_kind::RefreshKind};

// A full refresh periodically removes accumulation from the fast OTP waveform.
const MAX_PARTIAL_REFRESHES: u8 = 10;
// The fast waveform is qualified for small updates, not whole-screen redraws.
const MAX_PARTIAL_CHANGED_PIXELS: u32 = 1024;

#[derive(Default)]
pub(crate) struct History {
	frame: Vec<u8>,
	valid: bool,
	partial_count: u8,
}

impl History {
	pub(crate) const fn new() -> Self {
		Self {
			frame: Vec::new(),
			valid: false,
			partial_count: 0,
		}
	}

	pub(crate) fn present(
		&mut self,
		frame: &[u8],
		force_full: bool,
		update: impl FnOnce(&[u8], Option<&[u8]>) -> Result<(), DisplayError>,
	) -> Result<RefreshKind, DisplayError> {
		if frame.len() != FRAME_BYTES {
			return Err(DisplayError::InvalidCanvas);
		}

		if !force_full && self.valid && self.frame == frame {
			return Ok(RefreshKind::Unchanged);
		}

		if self.frame.is_empty() {
			self.frame
				.try_reserve_exact(FRAME_BYTES)
				.map_err(|_| DisplayError::OutOfMemory)?;
			self.frame.resize(FRAME_BYTES, 0xff);
		}

		let partial = !force_full
			&& self.valid
			&& self.partial_count < MAX_PARTIAL_REFRESHES
			&& self
				.frame
				.iter()
				.zip(frame)
				.map(|(old, new)| (old ^ new).count_ones())
				.sum::<u32>()
				<= MAX_PARTIAL_CHANGED_PIXELS;
		let result = update(frame, partial.then_some(self.frame.as_slice()));
		if let Err(error) = result {
			self.valid = false;
			self.partial_count = 0;
			return Err(error);
		}

		self.frame.copy_from_slice(frame);
		self.valid = true;
		if partial {
			self.partial_count += 1;
			Ok(RefreshKind::Partial)
		} else {
			self.partial_count = 0;
			Ok(RefreshKind::Full)
		}
	}
}

#[cfg(test)]
mod tests {
	use super::*;

	#[test]
	fn large_changes_require_full_refresh() {
		let mut history = History::new();
		let mut frame = vec![0xff; FRAME_BYTES];
		history.present(&frame, false, |_, _| Ok(())).unwrap();
		frame[..128].fill(0);
		assert_eq!(
			history.present(&frame, false, |_, previous| {
				assert!(previous.is_some());
				Ok(())
			}),
			Ok(RefreshKind::Partial)
		);
		frame[128..257].fill(0);
		assert_eq!(
			history.present(&frame, false, |_, previous| {
				assert!(previous.is_none());
				Ok(())
			}),
			Ok(RefreshKind::Full)
		);
	}

	#[test]
	fn auto_refresh_is_bounded_and_recovers_after_failure() {
		let mut history = History::default();
		let mut frame = vec![0xff; FRAME_BYTES];
		assert_eq!(
			history.present(&frame, false, |_, previous| {
				assert!(previous.is_none());
				Ok(())
			}),
			Ok(RefreshKind::Full)
		);
		assert_eq!(
			history.present(&frame, false, |_, _| panic!("unchanged")),
			Ok(RefreshKind::Unchanged)
		);
		for i in 0..MAX_PARTIAL_REFRESHES {
			frame[i as usize] = 0;
			assert_eq!(
				history.present(&frame, false, |next, previous| {
					assert_ne!(previous.unwrap(), next);
					Ok(())
				}),
				Ok(RefreshKind::Partial)
			);
		}

		frame[100] = 0;
		assert_eq!(
			history.present(&frame, false, |_, previous| {
				assert!(previous.is_none());
				Err(DisplayError::BusyTimeout)
			}),
			Err(DisplayError::BusyTimeout)
		);
		assert_eq!(
			history.present(&frame, false, |_, previous| {
				assert!(previous.is_none());
				Ok(())
			}),
			Ok(RefreshKind::Full)
		);
		assert_eq!(
			history.present(&frame, true, |_, previous| {
				assert!(previous.is_none());
				Ok(())
			}),
			Ok(RefreshKind::Full)
		);
	}
}
