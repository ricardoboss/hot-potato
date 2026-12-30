pub(crate) const DEFAULT_SERVER: &str = "pool.ntp.org";
pub(crate) const MAX_SERVER_BYTES: usize = 253;

pub(crate) fn validate_server(bytes: &[u8]) -> Result<&str, &'static str> {
	let server = core::str::from_utf8(bytes).map_err(|_| "invalid NTP server")?;
	if server.is_empty()
		|| server.len() > MAX_SERVER_BYTES
		|| !server.split('.').all(|label| {
			!label.is_empty()
				&& label.len() <= 63
				&& !label.starts_with('-')
				&& !label.ends_with('-')
				&& label
					.bytes()
					.all(|byte| byte.is_ascii_alphanumeric() || byte == b'-')
		}) {
		return Err("invalid NTP server hostname or IPv4 address");
	}

	Ok(server)
}

#[cfg(test)]
mod tests {
	use super::*;

	#[test]
	fn server_validation() {
		for value in [DEFAULT_SERVER, "192.168.1.1", "clock", "a-b.lan"] {
			assert_eq!(validate_server(value.as_bytes()), Ok(value));
		}
		for value in [
			"",
			"http://pool.ntp.org",
			"-a.lan",
			"a..lan",
			"a\0b",
			"a:123",
			"a b",
		] {
			assert!(validate_server(value.as_bytes()).is_err());
		}
		assert!(validate_server(&[b'a'; 254]).is_err());
	}
}
