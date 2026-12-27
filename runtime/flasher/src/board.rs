use anyhow::{Context, Result};
use serde::Serialize;
use serialport::{SerialPortType, UsbPortInfo};

#[derive(Serialize)]
struct Board {
	port: String,
	vid: u16,
	pid: u16,
	manufacturer: Option<String>,
	product: Option<String>,
	candidate: bool,
}

impl Board {
	fn new(port: String, info: UsbPortInfo) -> Self {
		Self {
			port,
			vid: info.vid,
			pid: info.pid,
			manufacturer: info.manufacturer,
			product: info.product,
			candidate: is_candidate(info.vid, info.pid),
		}
	}
}

// A USB bridge identifies a possible development board, not the chip behind it.
fn is_candidate(vid: u16, pid: u16) -> bool {
	matches!(
		(vid, pid),
		(0x10c4, 0xea60 | 0xea70 | 0xea71)
			| (0x1a86, 0x7523 | 0x5523 | 0x55d3 | 0x55d4 | 0x55d5)
			| (0x0403, 0x6001 | 0x6010 | 0x6011 | 0x6014 | 0x6015)
			| (0x303a, 0x1001 | 0x0002)
	)
}

pub(crate) fn list() -> Result<()> {
	let mut boards: Vec<_> = serialport::available_ports()
		.context("Could not enumerate serial ports")?
		.into_iter()
		.filter_map(|port| match port.port_type {
			SerialPortType::UsbPort(info) => Some(Board::new(port.port_name, info)),
			_ => None,
		})
		.collect();
	boards.sort_by(|first, second| first.port.cmp(&second.port));

	println!("{}", serde_json::to_string(&boards)?);

	Ok(())
}

#[cfg(test)]
mod tests {
	use super::*;

	#[test]
	fn known_bridges_are_candidates() {
		assert!(is_candidate(0x1a86, 0x55d4));
		assert!(is_candidate(0x10c4, 0xea60));
		assert!(is_candidate(0x0403, 0x6001));
		assert!(is_candidate(0x303a, 0x1001));
		assert!(!is_candidate(0x1a86, 0x1234));
		assert!(!is_candidate(0xffff, 0xffff));
	}

	#[test]
	fn listing_uses_numeric_usb_ids() {
		let board = Board {
			port: "COM3".to_owned(),
			vid: 0x1a86,
			pid: 0x55d4,
			manufacturer: None,
			product: Some("USB serial".to_owned()),
			candidate: true,
		};
		let value = serde_json::to_value(board).unwrap();

		assert_eq!(value["port"], "COM3");
		assert_eq!(value["vid"], 0x1a86);
		assert_eq!(value["pid"], 0x55d4);
		assert_eq!(value["manufacturer"], serde_json::Value::Null);
		assert_eq!(value["candidate"], true);
	}
}
