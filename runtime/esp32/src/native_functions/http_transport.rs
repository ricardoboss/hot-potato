use std::{
	io::{self, Read},
	time::{Duration, Instant},
};

use super::{http_body::read_bounded, http_error::HttpError};

const MAX_HEADER_BYTES: usize = 4096;
const MAX_STATUS_LINE_BYTES: usize = 128;

fn io_error(error: io::Error) -> HttpError {
	match error.kind() {
		io::ErrorKind::TimedOut | io::ErrorKind::WouldBlock => HttpError::Timeout,
		io::ErrorKind::OutOfMemory => HttpError::OutOfMemory,
		_ => HttpError::Transport,
	}
}

fn request_error(error: minreq::Error) -> HttpError {
	match error {
		minreq::Error::IoError(error) => io_error(error),
		minreq::Error::InvalidProtocol | minreq::Error::HttpsFeatureNotEnabled => {
			HttpError::InvalidRequest
		},
		_ => HttpError::Transport,
	}
}

fn check_timeout(start: Instant, timeout: Duration) -> Result<(), HttpError> {
	if start.elapsed() >= timeout {
		Err(HttpError::Timeout)
	} else {
		Ok(())
	}
}

fn expected_length(status: u16, headers: &[(String, String)]) -> Result<Option<usize>, HttpError> {
	if !(200..=599).contains(&status) {
		return Err(HttpError::Transport);
	}

	let mut length = None;
	let mut chunked = false;
	for (name, value) in headers {
		if name.trim() != name {
			return Err(HttpError::Transport);
		}

		let value = value.trim();
		if name.eq_ignore_ascii_case("content-length") {
			if value.is_empty() || !value.bytes().all(|byte| byte.is_ascii_digit()) {
				return Err(HttpError::Transport);
			}

			let next = value.parse::<usize>().map_err(|_| HttpError::Transport)?;
			if length.is_some_and(|previous| previous != next) {
				return Err(HttpError::Transport);
			}

			length = Some(next);
		} else if name.eq_ignore_ascii_case("transfer-encoding") {
			if chunked || !value.eq_ignore_ascii_case("chunked") {
				return Err(HttpError::Transport);
			}

			chunked = true;
		}
	}

	if chunked && length.is_some() {
		return Err(HttpError::Transport);
	}

	if matches!(status, 204 | 304) {
		return Ok(Some(0));
	}

	Ok(length)
}

pub(super) fn get(
	url: &str,
	timeout: Duration,
	bytes: &mut [u8],
) -> Result<(u16, usize), HttpError> {
	validate_url(url)?;
	let start = Instant::now();
	let mut response = minreq::get(url)
		.with_header("Connection", "close")
		.with_follow_redirects(false)
		.with_max_headers_size(MAX_HEADER_BYTES)
		.with_max_status_line_length(MAX_STATUS_LINE_BYTES)
		.with_timeout(timeout.as_secs())
		.send_lazy()
		.map_err(request_error)?;
	check_timeout(start, timeout)?;
	let status = response.status_code;
	let expected = expected_length(status, &response.headers)?;
	let length = read_bounded(bytes, expected, |buffer| {
		check_timeout(start, timeout)?;
		let count = response.read(buffer).map_err(io_error)?;
		check_timeout(start, timeout)?;

		Ok(count)
	})?;

	Ok((status, length))
}

fn endpoint(authority: &str) -> Result<(&str, u16), HttpError> {
	let (host, port) = if let Some(ip) = authority.strip_prefix('[') {
		let (host, tail) = ip.split_once(']').ok_or(HttpError::InvalidRequest)?;
		host.parse::<std::net::Ipv6Addr>()
			.map_err(|_| HttpError::InvalidRequest)?;
		let port = if tail.is_empty() {
			"80"
		} else {
			tail.strip_prefix(':').ok_or(HttpError::InvalidRequest)?
		};
		(host, port)
	} else {
		authority.rsplit_once(':').unwrap_or((authority, "80"))
	};
	let port = port.parse::<u16>().map_err(|_| HttpError::InvalidRequest)?;
	if host.is_empty()
		|| port == 0
		|| host.contains('@')
		|| (!authority.starts_with('[') && host.contains([':', '[', ']']))
	{
		return Err(HttpError::InvalidRequest);
	}
	Ok((host, port))
}

fn parse_url(url: &str) -> Result<(&str, u16, &str, &str), HttpError> {
	let uri = url
		.strip_prefix("http://")
		.ok_or(HttpError::InvalidRequest)?;
	if url.bytes().any(|b| !b.is_ascii_graphic()) || url.contains('\\') {
		return Err(HttpError::InvalidRequest);
	}
	let boundary = uri.find(['/', '?', '#']).unwrap_or(uri.len());
	let authority = &uri[..boundary];
	let path = uri[boundary..].split('#').next().unwrap_or_default();
	let (host, port) = endpoint(authority)?;

	Ok((host, port, authority, path))
}

pub(super) fn validate_url(url: &str) -> Result<(), HttpError> {
	parse_url(url).map(|_| ())
}

#[cfg(test)]
mod tests {
	use super::*;
	use std::{io::Write, net::TcpListener, thread};

	fn request(response: &[u8], max: usize) -> Result<(u16, Vec<u8>), HttpError> {
		let listener = TcpListener::bind("127.0.0.1:0").unwrap();
		let addr = listener.local_addr().unwrap();
		let response = response.to_vec();
		let server = thread::spawn(move || {
			let (mut stream, _) = listener.accept().unwrap();
			stream
				.set_read_timeout(Some(Duration::from_secs(2)))
				.unwrap();
			let mut header = Vec::new();
			while !header.ends_with(b"\r\n\r\n") {
				let mut byte = [0];
				stream.read_exact(&mut byte).unwrap();
				header.push(byte[0]);
			}
			assert!(header.starts_with(b"GET /data?q=1 HTTP/1.1\r\n"));
			stream.write_all(&response).unwrap();
		});
		let mut buffer = vec![0; max];
		let result = get(
			&format!("http://{addr}/data?q=1"),
			Duration::from_secs(3),
			&mut buffer,
		);
		server.join().unwrap();
		result.map(|(status, length)| {
			buffer.truncate(length);
			(status, buffer)
		})
	}
	#[test]
	fn length_and_status() {
		assert_eq!(
			request(b"HTTP/1.1 404 Not Found\r\nContent-Length: 3\r\n\r\nabc", 3),
			Ok((404, b"abc".to_vec()))
		);
	}
	#[test]
	fn chunked_and_trailers() {
		assert_eq!(request(b"HTTP/1.1 200 OK\r\nTransfer-Encoding: chunked\r\n\r\n2\r\nab\r\n1\r\nc\r\n0\r\nX-Test: done\r\n\r\n", 3), Ok((200, b"abc".to_vec())));
	}
	#[test]
	fn close_delimited() {
		assert_eq!(
			request(b"HTTP/1.0 200 OK\r\n\r\nabc", 3),
			Ok((200, b"abc".to_vec()))
		);
	}
	#[test]
	fn oversized_and_truncated() {
		assert_eq!(
			request(b"HTTP/1.1 200 OK\r\nContent-Length: 3\r\n\r\nabc", 2),
			Err(HttpError::ResponseTooLarge)
		);
		assert_eq!(
			request(b"HTTP/1.1 200 OK\r\nContent-Length: 4\r\n\r\nabc", 4),
			Err(HttpError::Transport)
		);
		assert_eq!(
			request(
				b"HTTP/1.1 200 OK\r\nTransfer-Encoding: chunked\r\n\r\n3\r\nabc\r\n0\r\n\r\n",
				2
			),
			Err(HttpError::ResponseTooLarge)
		);
	}
	#[test]
	fn invalid_urls_are_rejected_before_io() {
		for url in [
			"https://example.com/",
			"http:///",
			"http://host:0/",
			"http://host:invalid/",
			"http://user@host/",
			"http://host/\r\nInjected: yes",
			"http://[invalid]/",
			"http://::1/",
		] {
			assert_eq!(validate_url(url), Err(HttpError::InvalidRequest));
		}

		assert_eq!(
			parse_url("http://[::1]:8080?q=1#fragment"),
			Ok(("::1", 8080, "[::1]:8080", "?q=1"))
		);
	}

	#[test]
	fn redirect_and_empty_responses_are_not_followed() {
		assert_eq!(request(b"HTTP/1.1 302 Found\r\nLocation: https://example.com/\r\nContent-Length: 0\r\n\r\n", 0), Ok((302, vec![])));
		assert_eq!(
			request(
				b"HTTP/1.1 100 Continue\r\n\r\nHTTP/1.1 204 No Content\r\n\r\n",
				0
			),
			Err(HttpError::Transport)
		);
	}

	#[test]
	fn malformed_framing_does_not_return_success() {
		for response in [
			b"HTTP/1.1 200 OK\r\nContent-Length: 1\r\nContent-Length: 2\r\n\r\nab".as_slice(),
			b"HTTP/1.1 200 OK\r\nContent-Length: +1\r\n\r\na",
			b"HTTP/1.1 200 OK\r\nContent-Length : 1\r\n\r\na",
			b"HTTP/1.1 200 OK\r\nContent-Length: 1\r\nTransfer-Encoding: chunked\r\n\r\n0\r\n\r\n",
			b"HTTP/1.1 200 OK\r\nTransfer-Encoding: chunked\r\n\r\n1\r\na!!0\r\n\r\n",
		] {
			assert_eq!(request(response, 4), Err(HttpError::Transport));
		}
	}

	#[test]
	fn invalid_utf8_header_returns_transport_error() {
		assert_eq!(
			request(
				b"HTTP/1.1 200 OK\r\nX-Other: \xff\r\nContent-Length: 1\r\n\r\na",
				1
			),
			Err(HttpError::Transport)
		);
	}
	#[test]
	fn oversized_headers_are_rejected() {
		let mut response = b"HTTP/1.1 200 OK\r\nX-Oversized: ".to_vec();
		response.resize(MAX_HEADER_BYTES + 150, b'a');
		response.extend_from_slice(b"\r\n\r\n");
		assert_eq!(request(&response, 0), Err(HttpError::Transport));
	}

	#[test]
	fn empty_response_has_no_body() {
		assert_eq!(
			request(b"HTTP/1.1 204 No Content\r\n\r\n", 0),
			Ok((204, vec![]))
		);
	}

	#[test]
	fn socket_out_of_memory_is_typed() {
		assert_eq!(
			io_error(io::Error::from(io::ErrorKind::OutOfMemory)),
			HttpError::OutOfMemory
		);
	}
}
