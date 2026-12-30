#[path = "../esp32/src/wifi_credentials.rs"]
mod wifi_credentials;

use wifi_credentials::{MAX_CREDENTIAL_BYTES, WifiCredentials};

fn payload(ssid: &[u8], password: &[u8]) -> Vec<u8> {
	let mut bytes = vec![1, ssid.len() as u8, password.len() as u8];
	bytes.extend_from_slice(ssid);
	bytes.extend_from_slice(password);
	bytes
}

#[test]
fn credential_record_round_trips_and_validates_bounds() {
	let data = payload("tést".as_bytes(), b"fake-password");
	let credentials = WifiCredentials::decode(&data).unwrap();
	assert_eq!(credentials.ssid, "tést");
	assert_eq!(credentials.password, "fake-password");
	let full = payload(&[b's'; 32], &[b'a'; 64]);
	assert_eq!(full.len(), MAX_CREDENTIAL_BYTES);
	assert!(WifiCredentials::decode(&full).is_ok());

	for data in [
		payload(b"", b"fake-password"),
		payload(&[b's'; 33], b"fake-password"),
		payload(b"test", b"short"),
		payload(b"test", &[b'g'; 64]),
		payload(b"test", &[b'a'; 65]),
		payload(&[0xff], b"fake-password"),
		payload(b"bad\0ssid", b"fake-password"),
		payload(b"test", b"bad\npassword"),
		vec![2, 1, 8, 0],
		vec![1, 32, 64, 0],
	] {
		assert!(WifiCredentials::decode(&data).is_err());
	}
}
