pub(crate) const MAX_CREDENTIAL_BYTES: usize = 3 + 32 + 64;

/// The same versioned representation is used by USB provisioning and NVS.
pub(crate) struct WifiCredentials<'a> {
	pub(crate) ssid: &'a str,
	pub(crate) password: &'a str,
}

impl<'a> WifiCredentials<'a> {
	pub(crate) fn decode(payload: &'a [u8]) -> Result<Self, &'static str> {
		let [1, ssid_len, password_len, rest @ ..] = payload else {
			return Err("invalid Wi-Fi configuration");
		};
		let (ssid_len, password_len) = (usize::from(*ssid_len), usize::from(*password_len));
		if !(1..=32).contains(&ssid_len)
			|| !(8..=64).contains(&password_len)
			|| rest.len() != ssid_len + password_len
		{
			return Err("invalid Wi-Fi credential lengths");
		}

		let (ssid, password) = rest.split_at(ssid_len);
		let ssid = core::str::from_utf8(ssid).map_err(|_| "invalid Wi-Fi SSID")?;
		if ssid.chars().any(char::is_control) {
			return Err("invalid Wi-Fi SSID");
		}
		if !password.iter().all(|byte| (32..=126).contains(byte))
			|| password_len == 64 && !password.iter().all(u8::is_ascii_hexdigit)
		{
			return Err("invalid WPA2 passphrase or PSK");
		}

		Ok(Self {
			ssid,
			password: core::str::from_utf8(password).map_err(|_| "invalid Wi-Fi password")?,
		})
	}
}
