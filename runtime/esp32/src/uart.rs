use esp_idf_sys::{uart_driver_install, uart_port_t_UART_NUM_0, uart_read_bytes, uart_write_bytes};
use std::{
	io::{self, Write},
	ptr,
};

pub struct Uart;

impl Uart {
	pub fn open() -> io::Result<Self> {
		let result =
			unsafe { uart_driver_install(uart_port_t_UART_NUM_0, 4096, 0, 0, ptr::null_mut(), 0) };
		if result != 0 {
			return Err(io::Error::other(format!("UART driver: {result}")));
		}
		Ok(Self)
	}

	pub fn read(&mut self, buffer: &mut [u8], timeout_ticks: u32) -> io::Result<usize> {
		if buffer.is_empty() {
			return Ok(0);
		}
		let count = unsafe {
			uart_read_bytes(
				uart_port_t_UART_NUM_0,
				buffer.as_mut_ptr().cast(),
				buffer.len() as u32,
				timeout_ticks,
			)
		};
		usize::try_from(count).map_err(|_| io::Error::other("UART read failed"))
	}
}

impl Write for Uart {
	fn write(&mut self, buffer: &[u8]) -> io::Result<usize> {
		let count = unsafe {
			uart_write_bytes(uart_port_t_UART_NUM_0, buffer.as_ptr().cast(), buffer.len())
		};
		usize::try_from(count).map_err(|_| io::Error::other("UART write failed"))
	}
	fn flush(&mut self) -> io::Result<()> {
		Ok(())
	}
}
