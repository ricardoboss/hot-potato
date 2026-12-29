use std::io::Read;

#[path = "../esp32/src/native_functions/http_body.rs"]
mod http_body;
#[path = "../esp32/src/native_functions/http_error.rs"]
mod http_error;

use http_body::read_bounded;
use http_error::HttpError;

#[test]
fn response_body_limits_never_return_truncated_success() {
	let mut bytes = [0; 3];
	for (data, expected, result) in [
		(b"abc".as_slice(), Some(3), Ok(3)),
		(b"abc", None, Ok(3)),
		(b"ab", None, Ok(2)),
		(b"abcd", None, Err(HttpError::ResponseTooLarge)),
		(b"abcd", Some(4), Err(HttpError::ResponseTooLarge)),
		(b"ab", Some(3), Err(HttpError::Transport)),
	] {
		let mut source = data;
		assert_eq!(
			read_bounded(&mut bytes, expected, |buffer| Ok(source
				.read(buffer)
				.unwrap())),
			result
		);
	}
}

#[test]
fn zero_body_and_transport_errors_propagate() {
	assert_eq!(
		read_bounded(&mut [], Some(0), |_| panic!("unexpected read")),
		Ok(0)
	);
	for error in [
		HttpError::InvalidRequest,
		HttpError::Timeout,
		HttpError::OutOfMemory,
	] {
		assert_eq!(read_bounded(&mut [0; 1], None, |_| Err(error)), Err(error));
	}
	assert_eq!(
		read_bounded(&mut [], None, |_| Ok(1)),
		Err(HttpError::ResponseTooLarge)
	);
}
