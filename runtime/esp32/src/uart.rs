use std::{
	io::{self, Read, Write},
	ptr,
};

use esp_idf_sys::{uart_driver_install, uart_port_t_UART_NUM_0, uart_read_bytes, uart_write_bytes};

pub struct Uart;

impl Uart {
	pub fn open() -> io::Result<Self> {
		// ESP-IDF has already configured UART0 for 115200 baud and console pins.
		let result =
			unsafe { uart_driver_install(uart_port_t_UART_NUM_0, 4096, 0, 0, ptr::null_mut(), 0) };

		if result != 0 {
			return Err(io::Error::other(format!("UART driver: {result}")));
		}

		Ok(Self)
	}
}

impl Read for Uart {
	fn read(&mut self, buffer: &mut [u8]) -> io::Result<usize> {
		if buffer.is_empty() {
			return Ok(0);
		}

		let count = unsafe {
			uart_read_bytes(
				uart_port_t_UART_NUM_0,
				buffer.as_mut_ptr().cast(),
				buffer.len() as u32,
				100,
			)
		};

		match count {
			0 => Err(io::ErrorKind::TimedOut.into()),
			1.. => Ok(count as usize),
			_ => Err(io::Error::other("UART read failed")),
		}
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
