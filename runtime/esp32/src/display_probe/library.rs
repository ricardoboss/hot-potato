use epd_ssd1680::epd::{BorderMode, DisplayMode, DisplayRam, EPD213, Epd, Error as DriverError};
use esp_idf_hal::delay::FreeRtos;

use super::{error::Error, panel::Panel};

impl Panel {
	pub(super) fn refresh(&mut self, frame: &[u8]) -> Result<(), Error> {
		// Match the exact board's established gate scan and update control settings.
		let model = EPD213.with_driver_output([0x27, 0x01, 0]);
		let mut driver = Epd::new(
			model,
			&mut self.spi,
			&mut self.dc,
			&mut self.reset,
			&mut self.busy,
			FreeRtos,
		);
		driver.border_mode = BorderMode::GsTransition {
			lut: 1,
			vcom_at_red: false,
		};
		driver.busy_timeout_ms = super::BUSY_TIMEOUT_MS;
		let map = |error| match error {
			DriverError::BusyTimeout => Error::BusyTimeout,
			DriverError::BadFrameLength { .. } => Error::InvalidPattern,
			_ => Error::Io,
		};
		super::stage(2);
		driver.init().map_err(map)?;
		super::stage(4);
		driver.send_frame_to(frame, DisplayRam::Both).map_err(map)?;
		super::stage(6);
		driver.display_frame(true).map_err(map)?;
		super::stage(8);
		driver.sleep().map_err(map)
	}

	pub(super) fn refresh_partial(&mut self, frame: &mut [u8]) -> Result<(), Error> {
		let model = EPD213.with_driver_output([0x27, 0x01, 0]);
		let mut driver = Epd::new(
			model,
			&mut self.spi,
			&mut self.dc,
			&mut self.reset,
			&mut self.busy,
			FreeRtos,
		);
		driver.border_mode = BorderMode::GsTransition {
			lut: 1,
			vcom_at_red: false,
		};
		driver.busy_timeout_ms = super::BUSY_TIMEOUT_MS;
		driver.display_mode = DisplayMode::Fast;
		let map = |error| match error {
			DriverError::BusyTimeout => Error::BusyTimeout,
			DriverError::BadFrameLength { .. } => Error::InvalidPattern,
			_ => Error::Io,
		};
		super::stage(2);
		driver.init().map_err(map)?;
		super::stage(4);
		super::pattern::fill(2, frame)?;
		driver.send_frame_to(frame, DisplayRam::Red).map_err(map)?;
		super::pattern::fill(3, frame)?;
		driver.send_frame_to(frame, DisplayRam::Bw).map_err(map)?;
		super::stage(6);
		driver.display_frame(true).map_err(map)?;
		super::stage(8);
		driver.sleep().map_err(map)
	}
}
