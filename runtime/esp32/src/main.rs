#![deny(unsafe_code)]

use esp_idf_hal::{peripherals::Peripherals, reset::ResetReason};
use esp_idf_sys::{CONFIG_ESP_MAIN_TASK_STACK_SIZE, CONFIG_FREERTOS_HZ};
use hotpotato_vm::deployment::{
	APPLICATION_CHANGED, APPLICATION_CRASHED, APPLICATION_OUTPUT, BootDiagnostics, Deployment,
	ERROR, FrameHeader, FrameProgress, FrameReadError, FrameReceiver, INSTALL, MAX_PAYLOAD, PATCH,
	PERSISTENT_STATUS, RECEIVE_CREDIT, RESTART, RUNTIME_FAULT, RUNTIME_STARTED, RequestFrame,
	ResetCause, SUCCESS, TIME_CONFIGURE, TIME_OFFSET, TIME_STATUS, UPLOAD, WIFI_CONFIGURE,
	WIFI_FORGET, WIFI_STATUS,
};
use std::{io::Write, sync::LazyLock, time::Instant};

mod generated_bindings {
	include!("generated_bindings.rs");
}
mod app_partition;
mod clock;
mod clock_offset;
mod clock_server;
mod epaper;
mod native_functions;
mod native_worker;
mod persistent_app;
mod uart;
mod wifi;
mod wifi_credentials;
use clock::Clock;
use esp_idf_svc::nvs::{EspDefaultNvs, EspDefaultNvsPartition};
use native_worker::ResidentWorker;
use uart::Uart;
use wifi::Wifi;

const INTERBYTE_TIMEOUT_MS: u64 = 1000;

fn milliseconds() -> u64 {
	static START: LazyLock<Instant> = LazyLock::new(Instant::now);
	START.elapsed().as_millis() as u64
}

fn wait_ticks(now: u64, deadline: Option<u64>, partial: bool, last_byte: u64) -> u32 {
	let mut end = deadline.unwrap_or(u64::MAX);
	if partial {
		end = end.min(last_byte.saturating_add(INTERBYTE_TIMEOUT_MS));
	}
	if end == u64::MAX {
		return u32::MAX;
	}
	let milliseconds = end.saturating_sub(now);
	milliseconds
		.saturating_mul(u64::from(CONFIG_FREERTOS_HZ))
		.div_ceil(1000)
		.min(u64::from(u32::MAX)) as u32
}

fn poll_request(
	serial: &mut Uart,
	receiver: &mut FrameReceiver,
	mut ticks: u32,
	last_byte: &mut u64,
) -> Result<Option<RequestFrame>, FrameReadError> {
	let mut budget = MAX_PAYLOAD + FrameHeader::SIZE;
	while budget != 0 {
		let buffer = receiver.buffer();
		let length = buffer.len().min(budget);
		let count = match serial.read(&mut buffer[..length], ticks) {
			Ok(count) => count,
			Err(_) => {
				return Err(receiver.expire().unwrap_or(FrameReadError {
					correlation_id: 0,
					message: "UART read failed",
				}));
			},
		};
		if count == 0 {
			if receiver.has_partial()
				&& milliseconds().saturating_sub(*last_byte) >= INTERBYTE_TIMEOUT_MS
			{
				return Err(receiver.expire().expect("partial frame"));
			}
			return Ok(None);
		}
		*last_byte = milliseconds();
		budget -= count;
		match receiver.received(count)? {
			FrameProgress::Frame(frame) => return Ok(Some(frame)),
			FrameProgress::Credit {
				correlation_id,
				received,
			} => {
				respond(
					serial,
					RECEIVE_CREDIT,
					correlation_id,
					&received.to_le_bytes(),
				);
			},
			FrameProgress::Pending => {},
		}
		ticks = 0;
	}
	Ok(None)
}

fn reset_cause() -> ResetCause {
	match ResetReason::get() {
		ResetReason::Unknown => ResetCause::Unknown,
		ResetReason::PowerOn => ResetCause::PowerOn,
		ResetReason::ExternalPin => ResetCause::External,
		ResetReason::Software => ResetCause::Software,
		ResetReason::Panic => ResetCause::Panic,
		ResetReason::InterruptWatchdog => ResetCause::InterruptWatchdog,
		ResetReason::TaskWatchdog => ResetCause::TaskWatchdog,
		ResetReason::Watchdog => ResetCause::Watchdog,
		ResetReason::DeepSleep => ResetCause::DeepSleep,
		ResetReason::Brownout => ResetCause::Brownout,
		ResetReason::Sdio => ResetCause::Sdio,
		ResetReason::USBPeripheral => ResetCause::Usb,
		ResetReason::JTAG => ResetCause::Jtag,
		ResetReason::EfuseError => ResetCause::Efuse,
		ResetReason::PowerGlitch => ResetCause::PowerGlitch,
		ResetReason::CPULockup => ResetCause::CpuLockup,
	}
}

fn main() {
	esp_idf_sys::link_patches();
	let peripherals = Peripherals::take().expect("peripheral initialization failed");
	let mut serial = Uart::open(
		peripherals.uart0,
		peripherals.pins.gpio1,
		peripherals.pins.gpio3,
	)
	.expect("UART initialization failed");
	let partition = EspDefaultNvsPartition::take_with(false).ok();
	let wifi_storage = partition
		.as_ref()
		.and_then(|partition| EspDefaultNvs::new(partition.clone(), "hotpotato", true).ok());
	let time_storage =
		partition.and_then(|partition| EspDefaultNvs::new(partition, "hotpotato", true).ok());
	let mut wifi = Wifi::new(peripherals.modem, wifi_storage, milliseconds());
	let mut clock = Clock::new(time_storage, reset_cause());
	let boot = BootDiagnostics {
		reason: reset_cause(),
		main_stack_bytes: CONFIG_ESP_MAIN_TASK_STACK_SIZE,
	};
	epaper::initialize(
		peripherals.spi3,
		(
			peripherals.pins.gpio18,
			peripherals.pins.gpio23,
			peripherals.pins.gpio5,
			peripherals.pins.gpio17,
			peripherals.pins.gpio16,
			peripherals.pins.gpio4,
			peripherals.pins.gpio12,
			peripherals.pins.gpio39,
		),
	);
	let mut deployment = Deployment::with_target_bindings(generated_bindings::BINDINGS, Some(boot))
		.expect("invalid target binding registry")
		.with_target_commands(&[
			WIFI_CONFIGURE,
			WIFI_STATUS,
			WIFI_FORGET,
			TIME_CONFIGURE,
			TIME_STATUS,
			TIME_OFFSET,
			INSTALL,
			PERSISTENT_STATUS,
		]);
	let mut worker = ResidentWorker::default();
	let mut receiver = FrameReceiver::default();
	let mut last_byte = milliseconds();
	respond(&mut serial, RUNTIME_STARTED, 0, &boot.encode());
	let mut persistent = match persistent_app::open() {
		Ok(store) => Some(store),
		Err(error) => {
			respond(&mut serial, RUNTIME_FAULT, 0, error.as_bytes());
			None
		},
	};
	if let Some(store) = persistent.as_mut()
		&& let Some(hash) =
			persistent_app::boot(&mut deployment, store, milliseconds(), |message| {
				respond(&mut serial, RUNTIME_FAULT, 0, message.as_bytes())
			}) {
		respond(&mut serial, APPLICATION_CHANGED, 0, &hash);
	}

	loop {
		let now = milliseconds();
		let ticks = wait_ticks(
			now,
			[
				deployment.next_wake(now),
				worker.next_job_wake(&deployment, now),
				worker.deadline(now),
				wifi.deadline(),
			]
			.into_iter()
			.flatten()
			.min(),
			receiver.has_partial(),
			last_byte,
		);
		match poll_request(&mut serial, &mut receiver, ticks, &mut last_byte) {
			Ok(Some(frame)) => handle(
				&mut serial,
				&mut deployment,
				&mut wifi,
				&mut clock,
				persistent.as_mut(),
				frame,
			),
			Ok(None) => {},
			Err(error) => read_error(&mut serial, error),
		}

		service(
			&mut serial,
			&mut deployment,
			&mut worker,
			&mut wifi,
			&mut clock,
		);
	}
}

// Separate event and host command execution to avoid summing their temporary stacks.
#[inline(never)]
fn service(
	serial: &mut Uart,
	deployment: &mut Deployment,
	worker: &mut ResidentWorker,
	wifi: &mut Wifi,
	clock: &mut Clock,
) {
	// A complete pending host command takes precedence over the next callback.
	let now = milliseconds();
	wifi.poll(now);
	clock.poll(now);
	worker.poll(deployment, now);
	if let Err(error) = deployment.service(now, |message| {
		respond(serial, RUNTIME_FAULT, 0, message.as_bytes())
	}) {
		respond(serial, RUNTIME_FAULT, 0, error.message().as_bytes());
	}
	worker.start(deployment, now);
	while let Some(diagnostic) = deployment.take_application_diagnostic() {
		respond(serial, APPLICATION_OUTPUT, 0, diagnostic.as_bytes());
	}
	if let Some(fault) = deployment.take_application_fault() {
		respond(serial, APPLICATION_CRASHED, 0, fault.as_bytes());
	}
}

fn read_error(serial: &mut Uart, error: FrameReadError) {
	let command = if error.correlation_id == 0 {
		RUNTIME_FAULT
	} else {
		ERROR
	};
	respond(
		serial,
		command,
		error.correlation_id,
		error.message.as_bytes(),
	);
}

// Keep command-specific temporaries off the persistent event-loop stack.
#[inline(never)]
fn handle(
	serial: &mut Uart,
	deployment: &mut Deployment,
	wifi: &mut Wifi,
	clock: &mut Clock,
	persistent: Option<&mut persistent_app::Store>,
	mut frame: RequestFrame,
) {
	let header = frame.header;
	if matches!(header.command, INSTALL | PERSISTENT_STATUS) {
		let result = match (persistent, header.command) {
			(Some(store), INSTALL) => deployment.install_at(store, frame.payload, milliseconds()),
			(Some(store), PERSISTENT_STATUS) if frame.payload.is_empty() => {
				persistent_app::status(deployment, store)
			},
			_ => Err("persistent application storage unavailable or invalid request".into()),
		};
		match result {
			Ok(message) => respond(
				serial,
				if header.command == INSTALL {
					APPLICATION_CHANGED
				} else {
					SUCCESS
				},
				header.correlation_id,
				&message,
			),
			Err(error) => respond(
				serial,
				error.status(),
				header.correlation_id,
				error.message().as_bytes(),
			),
		}
		return;
	}
	if matches!(header.command, TIME_CONFIGURE | TIME_STATUS | TIME_OFFSET) {
		let result = match header.command {
			TIME_CONFIGURE => clock.configure(&frame.payload).map(str::to_owned),
			TIME_OFFSET => clock.configure_offset(&frame.payload),
			TIME_STATUS if frame.payload.is_empty() => Ok(clock.status()),
			_ => Err("invalid time command payload"),
		};
		match result {
			Ok(message) => respond(serial, SUCCESS, header.correlation_id, message.as_bytes()),
			Err(error) => respond(serial, ERROR, header.correlation_id, error.as_bytes()),
		}
		return;
	}
	if matches!(header.command, WIFI_CONFIGURE | WIFI_STATUS | WIFI_FORGET) {
		let result = match header.command {
			WIFI_CONFIGURE => wifi.configure(&frame.payload, milliseconds()),
			WIFI_STATUS if frame.payload.is_empty() => Ok(wifi.status()),
			WIFI_FORGET if frame.payload.is_empty() => wifi.forget(),
			_ => Err("invalid Wi-Fi command payload"),
		};
		if header.command == WIFI_CONFIGURE {
			frame.payload.fill(0);
		}
		match result {
			Ok(message) => respond(serial, SUCCESS, header.correlation_id, message.as_bytes()),
			Err(error) => respond(serial, ERROR, header.correlation_id, error.as_bytes()),
		}
		return;
	}
	match deployment.handle_at(header.command, frame.payload, milliseconds()) {
		Ok(message) => {
			let command = if matches!(header.command, UPLOAD | PATCH | RESTART) {
				APPLICATION_CHANGED
			} else {
				SUCCESS
			};
			respond(serial, command, header.correlation_id, &message);
		},
		Err(error) => respond(
			serial,
			error.status(),
			header.correlation_id,
			error.message().as_bytes(),
		),
	}
}
fn respond(serial: &mut Uart, command: u8, correlation_id: u32, payload: &[u8]) {
	let header = FrameHeader::new(command, correlation_id, payload).encode();
	if serial.write_all(&header).is_ok() {
		let _ = serial.write_all(payload);
	}
}
