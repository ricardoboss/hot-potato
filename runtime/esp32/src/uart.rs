use esp_idf_hal::{
	delay::BLOCK,
	gpio::{Gpio1, Gpio3},
	uart::UART0,
	uart::{UartDriver, config::Config},
};
use esp_idf_sys::ESP_ERR_TIMEOUT;
use hotpotato_vm::deployment::RECEIVE_WINDOW;
use std::io::{self, Write};

pub struct Uart(UartDriver<'static>);

impl Uart {
	pub fn open(uart: UART0<'static>, tx: Gpio1<'static>, rx: Gpio3<'static>) -> io::Result<Self> {
		let config = Config::new()
			.rx_fifo_size(2 * RECEIVE_WINDOW)
			.tx_fifo_size(0)
			.queue_size(0);
		let driver = UartDriver::new(uart, tx, rx, None::<Gpio3>, None::<Gpio1>, &config)
			.map_err(io::Error::other)?;

		Ok(Self(driver))
	}

	pub fn read(&mut self, buffer: &mut [u8], timeout_ticks: u32) -> io::Result<usize> {
		match self.0.read(buffer, timeout_ticks) {
			Ok(count) => Ok(count),
			Err(error) if error.code() == ESP_ERR_TIMEOUT => Ok(0),
			Err(error) => Err(io::Error::other(error)),
		}
	}
}

impl Write for Uart {
	fn write(&mut self, buffer: &[u8]) -> io::Result<usize> {
		self.0.write(buffer).map_err(io::Error::other)
	}
	fn flush(&mut self) -> io::Result<()> {
		self.0.wait_tx_done(BLOCK).map_err(io::Error::other)
	}
}
