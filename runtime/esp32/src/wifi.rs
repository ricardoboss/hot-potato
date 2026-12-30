use std::sync::atomic::{AtomicBool, Ordering};

use esp_idf_hal::modem::Modem;
use esp_idf_svc::{
	eventloop::EspSystemEventLoop,
	nvs::{EspDefaultNvs, EspDefaultNvsPartition},
	wifi::{AuthMethod, ClientConfiguration, Configuration, EspWifi},
};

use crate::wifi_credentials::{MAX_CREDENTIAL_BYTES, WifiCredentials};

const KEY: &str = "wifi";
const RETRY_MS: u64 = 5000;
static CONNECTED: AtomicBool = AtomicBool::new(false);

pub(crate) fn connected() -> bool {
	CONNECTED.load(Ordering::Acquire)
}

/// Device-owned configuration and asynchronous station connection; independent of application uploads.
pub(crate) struct Wifi {
	modem: Option<Modem<'static>>,
	driver: Option<EspWifi<'static>>,
	storage: Option<EspDefaultNvs>,
	configured: bool,
	record_error: bool,
	deadline: Option<u64>,
}

impl Wifi {
	// Keep Wi-Fi provisioning temporaries out of the resident event-loop stack frame.
	#[inline(never)]
	pub(crate) fn new(modem: Modem<'static>, now: u64) -> Self {
		let storage = EspDefaultNvsPartition::take_with(false)
			.and_then(|partition| EspDefaultNvs::new(partition, "hotpotato", true))
			.ok();
		let mut wifi = Self {
			modem: Some(modem),
			driver: None,
			storage,
			configured: false,
			record_error: false,
			deadline: None,
		};
		match wifi.load() {
			Ok(Some(configuration)) => {
				wifi.configured = true;
				let _ = wifi.start(configuration, now);
			},
			Ok(None) => {},
			Err(_) => wifi.record_error = true,
		}

		wifi
	}

	fn storage(&self) -> Result<&EspDefaultNvs, &'static str> {
		self.storage.as_ref().ok_or("Wi-Fi storage unavailable")
	}

	fn load(&self) -> Result<Option<ClientConfiguration>, &'static str> {
		let mut bytes = [0; MAX_CREDENTIAL_BYTES];
		let result = self
			.storage()?
			.get_blob(KEY, &mut bytes)
			.map_err(|_| "Wi-Fi configuration read failed")
			.and_then(|value| value.map(Self::configuration).transpose());
		bytes.fill(0);

		result
	}

	fn configuration(payload: &[u8]) -> Result<ClientConfiguration, &'static str> {
		let credentials = WifiCredentials::decode(payload)?;
		Ok(ClientConfiguration {
			ssid: credentials
				.ssid
				.try_into()
				.map_err(|_| "invalid Wi-Fi SSID")?,
			password: credentials
				.password
				.try_into()
				.map_err(|_| "invalid Wi-Fi password")?,
			auth_method: AuthMethod::WPA2Personal,
			..Default::default()
		})
	}

	fn start(&mut self, configuration: ClientConfiguration, now: u64) -> Result<(), &'static str> {
		self.deadline = None;
		CONNECTED.store(false, Ordering::Release);
		if self.driver.is_none() {
			let sysloop = EspSystemEventLoop::take().map_err(|_| "Wi-Fi event loop unavailable")?;
			let modem = self
				.modem
				.take()
				.ok_or("Wi-Fi initialization failed; reboot to retry")?;
			// The driver does not persist credentials itself; the resident service owns the NVS record.
			self.driver = Some(
				EspWifi::new(modem, sysloop, None)
					.map_err(|_| "Wi-Fi initialization failed; reboot to retry")?,
			);
		}
		let driver = self.driver.as_mut().expect("initialized Wi-Fi driver");
		if driver.is_started().unwrap_or(false) {
			driver.stop().map_err(|_| "Wi-Fi stop failed")?;
		}
		driver
			.set_configuration(&Configuration::Client(configuration))
			.map_err(|_| "Wi-Fi configuration failed")?;
		driver.start().map_err(|_| "Wi-Fi start failed")?;
		self.deadline = Some(now.saturating_add(250));

		Ok(())
	}

	pub(crate) fn configure(
		&mut self,
		payload: &[u8],
		now: u64,
	) -> Result<&'static str, &'static str> {
		let configuration = Self::configuration(payload)?;
		self.storage()?
			.set_blob(KEY, payload)
			.map_err(|_| "Wi-Fi configuration save failed")?;
		self.configured = true;
		self.record_error = false;
		self.start(configuration, now)
			.map_err(|_| "Wi-Fi configuration saved, but startup failed; reboot to retry")?;

		Ok("Wi-Fi saved; connecting")
	}

	pub(crate) fn status(&self) -> &'static str {
		if self.storage.is_none() {
			"Wi-Fi storage unavailable"
		} else if self.record_error {
			"Wi-Fi configuration unreadable; configure or forget"
		} else if !self.configured {
			"Wi-Fi not configured"
		} else if connected() {
			"Wi-Fi connected"
		} else if self.deadline.is_some() {
			"Wi-Fi connecting"
		} else {
			"Wi-Fi saved; startup failed"
		}
	}

	pub(crate) fn forget(&mut self) -> Result<&'static str, &'static str> {
		self.storage()?
			.remove(KEY)
			.map_err(|_| "Wi-Fi configuration removal failed")?;
		self.configured = false;
		self.record_error = false;
		self.deadline = None;
		CONNECTED.store(false, Ordering::Release);
		if let Some(driver) = &mut self.driver {
			if driver.is_started().unwrap_or(false) {
				driver
					.stop()
					.map_err(|_| "Wi-Fi credentials removed, but stop failed")?;
			}
			driver
				.set_configuration(&Configuration::None)
				.map_err(|_| "Wi-Fi credentials removed, but driver reset failed")?;
		}

		Ok("Wi-Fi forgotten")
	}

	pub(crate) fn deadline(&self) -> Option<u64> {
		self.deadline
	}

	pub(crate) fn poll(&mut self, now: u64) {
		if !self.deadline.is_some_and(|deadline| deadline <= now) {
			return;
		}
		let Some(driver) = &mut self.driver else {
			self.deadline = None;
			return;
		};
		let up = driver.is_up().unwrap_or(false);
		CONNECTED.store(up, Ordering::Release);
		let delay = if up || driver.is_connected().unwrap_or(false) {
			1000
		} else if driver.is_started().unwrap_or(false) {
			let _ = driver.connect();
			RETRY_MS
		} else {
			250
		};
		self.deadline = Some(now.saturating_add(delay));
	}
}
