use std::io::{Read, Write};

use hotpotato_vm::deployment::{Deployment, ERROR, FrameHeader, SUCCESS};

mod uart;

use uart::Uart;

fn main() {
	esp_idf_sys::link_patches();

	let mut serial = Uart::open().expect("UART initialization failed");
	let mut deployment = Deployment::default();
	println!("Hot Potato serial deployment ready");

	loop {
		let mut magic = [0; 4];

		while magic != FrameHeader::MAGIC {
			magic.rotate_left(1);

			if serial.read_exact(&mut magic[3..]).is_err() {
				magic = [0; 4];
			}
		}

		let mut bytes = [0; FrameHeader::SIZE];
		bytes[..4].copy_from_slice(&magic);

		if serial.read_exact(&mut bytes[4..]).is_err() {
			respond(&mut serial, ERROR, "incomplete header");
			continue;
		}

		let Some(header) = FrameHeader::decode(&bytes) else {
			respond(&mut serial, ERROR, "invalid frame header");
			continue;
		};
		let mut payload = Vec::new();

		if payload.try_reserve_exact(header.length).is_err() {
			respond(&mut serial, ERROR, "out of memory");
			continue;
		}

		payload.resize(header.length, 0);

		if serial.read_exact(&mut payload).is_err() {
			respond(&mut serial, ERROR, "incomplete payload");
			continue;
		}

		if !header.verify(&payload) {
			respond(&mut serial, ERROR, "invalid checksum");
			continue;
		}

		match deployment.handle(header.command, payload) {
			Ok(message) => respond(&mut serial, SUCCESS, &message),
			Err(message) => respond(&mut serial, ERROR, &message),
		}
	}
}

fn respond(serial: &mut Uart, command: u8, message: &str) {
	let payload = message.as_bytes();
	let header = FrameHeader::new(command, payload).encode();

	if serial.write_all(&header).is_ok() {
		let _ = serial.write_all(payload);
	}
}
