use epd_ssd1680::epd::{BorderMode, DisplayRam, EPD213, Epd, Error as DriverError};
use esp_idf_hal::{
	delay::FreeRtos,
	gpio::{Gpio4, Gpio5, Gpio12, Gpio16, Gpio17, Gpio18, Gpio23, Input, Output, PinDriver, Pull},
	spi::{
		SPI3, SpiDeviceDriver, SpiDriver,
		config::{Config, DriverConfig},
	},
	units::Hertz,
};

use super::error::DisplayError;

pub(super) struct Panel {
	spi: SpiDeviceDriver<'static, SpiDriver<'static>>,
	dc: PinDriver<'static, Output>,
	reset: PinDriver<'static, Output>,
	busy: PinDriver<'static, Input>,
	power: PinDriver<'static, Output>,
}

impl Panel {
	pub(super) fn new(
		spi: SPI3<'static>,
		pins: (
			Gpio18<'static>,
			Gpio23<'static>,
			Gpio5<'static>,
			Gpio17<'static>,
			Gpio16<'static>,
			Gpio4<'static>,
			Gpio12<'static>,
		),
	) -> Result<Self, DisplayError> {
		let (clock, mosi, select, dc, reset, busy, power) = pins;
		let mut power = PinDriver::output(power).map_err(|_| DisplayError::Io)?;
		power.set_low().map_err(|_| DisplayError::Io)?;
		let mut reset = PinDriver::output(reset).map_err(|_| DisplayError::Io)?;
		reset.set_low().map_err(|_| DisplayError::Io)?;
		let mut dc = PinDriver::output(dc).map_err(|_| DisplayError::Io)?;
		dc.set_low().map_err(|_| DisplayError::Io)?;
		let busy = PinDriver::input(busy, Pull::Floating).map_err(|_| DisplayError::Io)?;
		let spi = SpiDeviceDriver::new_single(
			spi,
			clock,
			mosi,
			None::<Gpio4>,
			Some(select),
			&DriverConfig::new(),
			&Config::new().baudrate(Hertz(4_000_000)).write_only(true),
		)
		.map_err(|_| DisplayError::Io)?;

		Ok(Self {
			spi,
			dc,
			reset,
			busy,
			power,
		})
	}

	pub(super) fn refresh(
		&mut self,
		frame: &[u8],
		previous: Option<&[u8]>,
	) -> Result<(), DisplayError> {
		let result = self
			.power
			.set_high()
			.map_err(|_| DisplayError::Io)
			.and_then(|_| {
				FreeRtos::delay_ms(20);
				self.write(frame, previous)
			});
		// Always attempt both shutdown operations, also after a failed transfer.
		let reset = self.reset.set_low().map_err(|_| DisplayError::Io);
		let power = self.power.set_low().map_err(|_| DisplayError::Io);

		result.and(reset).and(power)
	}

	fn write(&mut self, frame: &[u8], previous: Option<&[u8]>) -> Result<(), DisplayError> {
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
		driver.busy_timeout_ms = 12_000;

		let map = |error| match error {
			DriverError::BusyTimeout => DisplayError::BusyTimeout,
			DriverError::BadFrameLength { .. } => DisplayError::InvalidCanvas,
			_ => DisplayError::Io,
		};
		driver.init().map_err(map)?;
		if let Some(previous) = previous {
			driver
				.send_frame_to(previous, DisplayRam::Red)
				.map_err(map)?;
			driver.send_frame_to(frame, DisplayRam::Bw).map_err(map)?;
			let _ = driver.release();
			return self.panel_partial();
		}

		driver.send_frame_to(frame, DisplayRam::Both).map_err(map)?;
		driver.display_frame(true).map_err(map)?;
		driver.sleep().map_err(map)
	}

	fn command(&mut self, command: u8, data: &[u8]) -> Result<(), DisplayError> {
		self.dc.set_low().map_err(|_| DisplayError::Io)?;
		self.spi.write(&[command]).map_err(|_| DisplayError::Io)?;
		if !data.is_empty() {
			self.dc.set_high().map_err(|_| DisplayError::Io)?;
			self.spi.write(data).map_err(|_| DisplayError::Io)?;
		}

		Ok(())
	}

	fn update_sequence(&mut self, sequence: u8) -> Result<(), DisplayError> {
		self.command(0x22, &[sequence])?;
		self.command(0x20, &[])?;
		let until = std::time::Instant::now() + std::time::Duration::from_secs(12);
		FreeRtos::delay_ms(20);
		while self.busy.is_high() {
			if std::time::Instant::now() >= until {
				return Err(DisplayError::BusyTimeout);
			}

			FreeRtos::delay_ms(10);
		}

		Ok(())
	}

	fn panel_partial(&mut self) -> Result<(), DisplayError> {
		// OTP mode reports success without updating this glass. Load its
		// qualified waveform, retaining the panel's voltage configuration.
		self.command(0x32, &super::partial_waveform::PARTIAL_WAVEFORM)?;
		self.update_sequence(0xf8)?;
		self.update_sequence(0xcc)?;
		self.update_sequence(0x83)?;
		self.command(0x10, &[1])
	}
}
