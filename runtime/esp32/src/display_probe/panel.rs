use super::error::Error;
use esp_idf_hal::{
	delay::FreeRtos,
	gpio::{Gpio4, Gpio5, Gpio12, Gpio16, Gpio17, Gpio18, Gpio23, Input, Output, PinDriver, Pull},
	spi::{
		SPI3, SpiDeviceDriver, SpiDriver,
		config::{Config, DriverConfig},
	},
	units::Hertz,
};

pub(super) struct Panel {
	pub(super) spi: SpiDeviceDriver<'static, SpiDriver<'static>>,
	pub(super) dc: PinDriver<'static, Output>,
	pub(super) reset: PinDriver<'static, Output>,
	pub(super) busy: PinDriver<'static, Input>,
	power: PinDriver<'static, Output>,
	last_pattern: Option<u8>,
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
	) -> Result<Self, Error> {
		let (clock, mosi, select, dc, reset, busy, power) = pins;
		let mut power = PinDriver::output(power).map_err(|_| Error::Io)?;
		power.set_low().map_err(|_| Error::Io)?;
		let mut reset = PinDriver::output(reset).map_err(|_| Error::Io)?;
		reset.set_low().map_err(|_| Error::Io)?;
		let mut dc = PinDriver::output(dc).map_err(|_| Error::Io)?;
		dc.set_low().map_err(|_| Error::Io)?;
		let busy = PinDriver::input(busy, Pull::Floating).map_err(|_| Error::Io)?;
		let spi = SpiDeviceDriver::new_single(
			spi,
			clock,
			mosi,
			None::<Gpio4>,
			Some(select),
			&DriverConfig::new(),
			&Config::new().baudrate(Hertz(4_000_000)).write_only(true),
		)
		.map_err(|_| Error::Io)?;

		Ok(Self {
			spi,
			dc,
			reset,
			busy,
			power,
			last_pattern: None,
		})
	}

	pub(super) fn show(&mut self, pattern: u8, frame: &mut [u8]) -> Result<(), Error> {
		let partial = pattern == 3 && self.last_pattern == Some(2);
		super::mode(partial);
		super::stage(1);
		self.power.set_high().map_err(|_| Error::Io)?;
		FreeRtos::delay_ms(20);
		let result = if partial {
			self.refresh_partial(frame)
		} else {
			self.refresh(frame)
		};
		let reset = self.reset.set_low().map_err(|_| Error::Io);
		let power = self.power.set_low().map_err(|_| Error::Io);

		let result = result.and(reset).and(power);
		if result.is_ok() {
			self.last_pattern = Some(pattern);
			super::stage(9);
		} else {
			self.last_pattern = None;
		}

		result
	}
}
