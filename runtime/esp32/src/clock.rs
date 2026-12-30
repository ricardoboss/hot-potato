use std::{
	sync::{
		Mutex,
		atomic::{AtomicBool, AtomicI32, AtomicU32, Ordering},
	},
	time::{SystemTime, UNIX_EPOCH},
};

use esp_idf_svc::{
	nvs::EspDefaultNvs,
	sntp::{EspSntp, SntpConf},
};
use hotpotato_vm::deployment::ResetCause;

use crate::{
	clock_offset::{decode_offset, format_offset, valid_offset},
	clock_server::{DEFAULT_SERVER, MAX_SERVER_BYTES, validate_server},
};

const SERVER_KEY: &str = "ntp";
const OFFSET_KEY: &str = "offset";
const RETRY_MS: u64 = 5000;
// Reject the uninitialized ESP32 clock and its elapsed time since power-on.
const MIN_VALID_MILLISECONDS: u64 = 946_684_800_000;
static VALID: AtomicBool = AtomicBool::new(false);
static SYNCHRONIZED: AtomicBool = AtomicBool::new(false);
static CURRENT_SERVER: Mutex<String> = Mutex::new(String::new());
static CONFIGURATION_REVISION: AtomicU32 = AtomicU32::new(0);
static LOCAL_OFFSET: AtomicI32 = AtomicI32::new(0);

pub(crate) fn offset_minutes() -> i32 {
	LOCAL_OFFSET.load(Ordering::Acquire)
}

pub(crate) fn configuration_revision() -> u32 {
	CONFIGURATION_REVISION.load(Ordering::Acquire)
}

pub(crate) fn with_server_name<T>(read: impl FnOnce(&str) -> T) -> Option<T> {
	let server = CURRENT_SERVER.try_lock().ok()?;

	(!server.is_empty()).then(|| read(&server))
}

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
	configuration_error: bool,
	offset_error: bool,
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
		let mut offset_error = storage.is_none();
		let mut offset = 0;
		if let Some(storage) = &storage {
			match storage.get_i16(OFFSET_KEY) {
				Ok(Some(value)) if valid_offset(value) => offset = value,
				Ok(None) => {},
				_ => offset_error = true,
			}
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

		LOCAL_OFFSET.store(i32::from(offset), Ordering::Release);
		*CURRENT_SERVER.lock().expect("clock configuration") = if configuration_error {
			String::new()
		} else {
			server
		};

		Self {
			storage,
			configuration_error,
			offset_error,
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
		*CURRENT_SERVER.lock().expect("clock configuration") = server.to_owned();
		CONFIGURATION_REVISION.fetch_add(1, Ordering::Release);
		self.configuration_error = false;
		self.retry_at = 0;
		SYNCHRONIZED.store(false, Ordering::Release);

		Ok("NTP server saved; waiting for synchronization")
	}

	pub(crate) fn configure_offset(&mut self, payload: &[u8]) -> Result<String, &'static str> {
		let offset = decode_offset(payload)?;
		self.storage
			.as_ref()
			.ok_or("time configuration storage unavailable")?
			.set_i16(OFFSET_KEY, offset)
			.map_err(|_| "local UTC offset save failed")?;
		LOCAL_OFFSET.store(i32::from(offset), Ordering::Release);
		self.offset_error = false;

		Ok(format!("Local UTC offset saved: {}", format_offset(offset)))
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

		let server = CURRENT_SERVER.lock().expect("clock configuration");
		format!(
			"{time}; NTP {}: {state}; Local offset {}{}",
			if server.is_empty() {
				"unavailable"
			} else {
				server.as_str()
			},
			format_offset(offset_minutes() as i16),
			if self.offset_error {
				" (unavailable; using UTC)"
			} else {
				""
			},
		)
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
		let server = CURRENT_SERVER.lock().expect("clock configuration");
		configuration.servers[0] = &server;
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
