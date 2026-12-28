use std::io::{Read, Write};

use hotpotato_vm::deployment::{
	APPLICATION_CHANGED, APPLICATION_CRASHED, Deployment, ERROR, FrameHeader, PATCH, RUNTIME_FAULT, RUNTIME_STARTED,
	SUCCESS, UPLOAD,
};

mod uart;

use uart::Uart;

fn main() {
	esp_idf_sys::link_patches();

	let mut serial = Uart::open().expect("UART initialization failed");
	let mut deployment = Deployment::default();
	respond(&mut serial, RUNTIME_STARTED, 0, &[]);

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
			respond(&mut serial, RUNTIME_FAULT, 0, b"incomplete header");
			continue;
		}

		let Some(header) = FrameHeader::decode(&bytes) else {
			respond(&mut serial, RUNTIME_FAULT, 0, b"invalid frame header");
			continue;
		};
		if header.correlation_id == 0 {
			respond(
				&mut serial,
				RUNTIME_FAULT,
				0,
				b"missing request correlation ID",
			);
			continue;
		}

		let mut payload = Vec::new();

		if payload.try_reserve_exact(header.length).is_err() {
			respond(&mut serial, ERROR, header.correlation_id, b"out of memory");
			continue;
		}

		payload.resize(header.length, 0);

		if serial.read_exact(&mut payload).is_err() {
			respond(
				&mut serial,
				ERROR,
				header.correlation_id,
				b"incomplete payload",
			);
			continue;
		}

		if !header.verify(&payload) {
			respond(
				&mut serial,
				ERROR,
				header.correlation_id,
				b"invalid checksum",
			);
			continue;
		}

		match deployment.handle(header.command, payload) {
			Ok(message) => {
				let status = if matches!(header.command, UPLOAD | PATCH) {
					APPLICATION_CHANGED
				} else {
					SUCCESS
				};
				respond(&mut serial, status, header.correlation_id, &message);
			},
			Err(error) => respond(
				&mut serial,
				error.status(),
				header.correlation_id,
				error.message().as_bytes(),
			),
		}
		if let Some(fault) = deployment.take_application_fault() {
			respond(&mut serial, APPLICATION_CRASHED, 0, fault.as_bytes());
		}
	}
}

fn respond(serial: &mut Uart, command: u8, correlation_id: u32, payload: &[u8]) {
	let header = FrameHeader::new(command, correlation_id, payload).encode();

	if serial.write_all(&header).is_ok() {
		let _ = serial.write_all(payload);
	}
}
