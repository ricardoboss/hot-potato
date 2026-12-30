use std::{
	sync::atomic::{AtomicBool, Ordering},
	time::{SystemTime, UNIX_EPOCH},
};

use esp_idf_svc::{
	nvs::EspDefaultNvs,
	sntp::{EspSntp, SntpConf},
};
use hotpotato_vm::deployment::ResetCause;

use crate::clock_server::{DEFAULT_SERVER, MAX_SERVER_BYTES, validate_server};

const SERVER_KEY: &str = "ntp";
const RETRY_MS: u64 = 5000;
// Reject the uninitialized ESP32 clock and its elapsed time since power-on.
const MIN_VALID_MILLISECONDS: u64 = 946_684_800_000;
static VALID: AtomicBool = AtomicBool::new(false);
static SYNCHRONIZED: AtomicBool = AtomicBool::new(false);

fn system_milliseconds() -> Option<u64> {
	let value = u64::try_from(
		SystemTime::now()
			.duration_since(UNIX_EPOCH)
			.ok()?
			.as_millis(),
	)
	.ok()?;

	(value >= MIN_VALID_MILLISECONDS).then_some(value)
}

pub(crate) fn utc_milliseconds() -> Option<u64> {
	if !VALID.load(Ordering::Acquire) {
		return None;
	}

	system_milliseconds()
}

pub(crate) struct Clock {
	storage: Option<EspDefaultNvs>,
	server: String,
	configuration_error: bool,
	sntp: Option<EspSntp<'static>>,
	retry_at: u64,
}

impl Clock {
	#[inline(never)]
	pub(crate) fn new(storage: Option<EspDefaultNvs>, reset: ResetCause) -> Self {
		let retained = !matches!(
			reset,
			ResetCause::PowerOn
				| ResetCause::Brownout
				| ResetCause::PowerGlitch
				| ResetCause::Unknown
		) && system_milliseconds().is_some();
		VALID.store(retained, Ordering::Release);
		let mut server = DEFAULT_SERVER.to_owned();
		let mut configuration_error = false;
		if let Some(storage) = &storage {
			let mut bytes = [0; MAX_SERVER_BYTES];
			match storage.get_blob(SERVER_KEY, &mut bytes) {
				Ok(Some(value)) => match validate_server(value) {
					Ok(value) => server = value.to_owned(),
					Err(_) => configuration_error = true,
				},
				Ok(None) => {},
				Err(_) => configuration_error = true,
			}
		}

		Self {
			storage,
			server,
			configuration_error,
			sntp: None,
			retry_at: 0,
		}
	}

	pub(crate) fn configure(&mut self, payload: &[u8]) -> Result<&'static str, &'static str> {
		let server = validate_server(payload)?;
		self.storage
			.as_ref()
			.ok_or("time configuration storage unavailable")?
			.set_blob(SERVER_KEY, server.as_bytes())
			.map_err(|_| "NTP server configuration save failed")?;
		self.sntp = None;
		self.server = server.to_owned();
		self.configuration_error = false;
		self.retry_at = 0;
		SYNCHRONIZED.store(false, Ordering::Release);

		Ok("NTP server saved; waiting for synchronization")
	}

	pub(crate) fn status(&self) -> String {
		let source = if SYNCHRONIZED.load(Ordering::Acquire) {
			"NTP"
		} else {
			"RTC"
		};
		let time = match utc_milliseconds() {
			Some(value) => format!("UTC Unix milliseconds: {value} ({source})"),
			None => "UTC unavailable".to_owned(),
		};
		let state = if self.configuration_error {
			"configuration unreadable"
		} else if !crate::wifi::connected() {
			"waiting for Wi-Fi"
		} else if self.sntp.is_none() {
			"waiting to start"
		} else if SYNCHRONIZED.load(Ordering::Acquire) {
			"synchronized"
		} else {
			"waiting for synchronization"
		};

		format!("{time}; NTP {}: {state}", self.server)
	}

	#[inline(never)]
	pub(crate) fn poll(&mut self, now: u64) {
		if !crate::wifi::connected() {
			if self.sntp.take().is_some() {
				SYNCHRONIZED.store(false, Ordering::Release);
			}
			self.retry_at = 0;
			return;
		}
		if self.configuration_error || self.sntp.is_some() || now < self.retry_at {
			return;
		}
		let mut configuration = SntpConf::default();
		configuration.servers.fill("");
		configuration.servers[0] = &self.server;
		match EspSntp::new_with_callback(&configuration, |time| {
			let valid = time.as_millis() >= u128::from(MIN_VALID_MILLISECONDS);
			VALID.store(valid, Ordering::Release);
			SYNCHRONIZED.store(valid, Ordering::Release);
		}) {
			Ok(service) => self.sntp = Some(service),
			Err(_) => self.retry_at = now.saturating_add(RETRY_MS),
		}
	}
}
