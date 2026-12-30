use esp_idf_hal::delay::FreeRtos;
use std::time::{Duration, Instant};

use super::{error::Error, panel::Panel, pattern::FRAME_BYTES};

impl Panel {
	fn command(&mut self, command: u8, data: &[u8]) -> Result<(), Error> {
		self.dc.set_low().map_err(|_| Error::Io)?;
		self.spi.write(&[command]).map_err(|_| Error::Io)?;
		if !data.is_empty() {
			self.dc.set_high().map_err(|_| Error::Io)?;
			self.spi.write(data).map_err(|_| Error::Io)?;
		}

		Ok(())
	}

	fn wait_idle(&self) -> Result<(), Error> {
		let deadline = Instant::now() + Duration::from_millis(super::BUSY_TIMEOUT_MS.into());
		FreeRtos::delay_ms(10);
		while self.busy.is_high() {
			if Instant::now() >= deadline {
				return Err(Error::BusyTimeout);
			}
			FreeRtos::delay_ms(10);
		}

		Ok(())
	}

	fn reset_panel(&mut self) -> Result<(), Error> {
		super::stage(2);
		self.reset.set_high().map_err(|_| Error::Io)?;
		FreeRtos::delay_ms(10);
		self.reset.set_low().map_err(|_| Error::Io)?;
		FreeRtos::delay_ms(2);
		self.reset.set_high().map_err(|_| Error::Io)?;
		self.wait_idle()?;
		super::stage(3);
		self.command(0x12, &[])?;
		self.wait_idle()
	}

	fn position_ram(&mut self) -> Result<(), Error> {
		self.command(0x4e, &[0])?;
		self.command(0x4f, &[0, 0])
	}

	fn update_control(&mut self, flags: u8) -> Result<(), Error> {
		self.command(0x22, &[flags])?;
		self.command(0x20, &[])?;
		self.wait_idle()
	}

	fn configure(&mut self) -> Result<(), Error> {
		self.reset_panel()?;
		// Panel-specific gate configuration and RAM window (SSD1680).
		self.command(0x01, &[0x27, 0x01, 0])?;
		self.command(0x11, &[0x03])?;
		self.command(0x3c, &[0x05])?;
		self.command(0x21, &[0x00, 0x80])?;
		self.command(0x18, &[0x80])?;
		self.command(0x44, &[0, 15])?;
		self.command(0x45, &[0, 0, 249, 0])
	}

	pub(super) fn refresh(&mut self, frame: &[u8]) -> Result<(), Error> {
		if frame.len() != FRAME_BYTES {
			return Err(Error::InvalidPattern);
		}
		self.configure()?;

		// Establish both controller planes before the full waveform.
		super::stage(4);
		self.position_ram()?;
		self.command(0x26, frame)?;
		self.position_ram()?;
		self.command(0x24, frame)?;
		super::stage(5);
		self.update_control(0xf8)?;
		super::stage(6);
		self.update_control(0xf4)?;
		super::stage(7);
		self.update_control(0x83)?;
		super::stage(8);
		self.command(0x10, &[0x01])
	}
	/// Compare the controller's OTP fast waveform, restoring the old plane after power-off.
	pub(super) fn refresh_partial(&mut self, frame: &mut [u8]) -> Result<(), Error> {
		self.configure()?;
		super::stage(4);
		super::pattern::fill(2, frame)?;
		self.position_ram()?;
		self.command(0x26, frame)?;
		super::pattern::fill(3, frame)?;
		self.position_ram()?;
		self.command(0x24, frame)?;
		super::stage(6);
		self.update_control(0xff)?;
		super::stage(8);
		self.command(0x10, &[0x01])
	}
}
