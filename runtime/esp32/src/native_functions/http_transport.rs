use std::{
	io::{self, BufReader, Read, Write},
	net::{TcpStream, ToSocketAddrs},
	time::{Duration, Instant},
};

use super::{http_body::read_bounded, http_error::HttpError, http_framing::Framing};

const MAX_HEADER_BYTES: usize = 4096;
const MAX_LINE: usize = 128;

fn io_error(error: io::Error) -> HttpError {
	match error.kind() {
		io::ErrorKind::TimedOut | io::ErrorKind::WouldBlock => HttpError::Timeout,
		io::ErrorKind::OutOfMemory => HttpError::OutOfMemory,
		_ => HttpError::Transport,
	}
}

fn remaining(start: Instant, timeout: Duration) -> Result<Duration, HttpError> {
	timeout
		.checked_sub(start.elapsed())
		.filter(|duration| !duration.is_zero())
		.ok_or(HttpError::Timeout)
}

fn read(
	reader: &mut BufReader<TcpStream>,
	bytes: &mut [u8],
	start: Instant,
	timeout: Duration,
) -> Result<usize, HttpError> {
	let left = remaining(start, timeout)?;
	if reader.buffer().is_empty() {
		reader
			.get_ref()
			.set_read_timeout(Some(left))
			.map_err(io_error)?;
	}
	let count = reader.read(bytes).map_err(io_error)?;
	remaining(start, timeout)?;
	Ok(count)
}

fn exact(
	reader: &mut BufReader<TcpStream>,
	mut bytes: &mut [u8],
	start: Instant,
	timeout: Duration,
) -> Result<(), HttpError> {
	while !bytes.is_empty() {
		let count = read(reader, bytes, start, timeout)?;
		if count == 0 {
			return Err(HttpError::Transport);
		}
		bytes = &mut bytes[count..];
	}
	Ok(())
}

fn line(
	reader: &mut BufReader<TcpStream>,
	buffer: &mut [u8],
	start: Instant,
	timeout: Duration,
) -> Result<usize, HttpError> {
	for i in 0..buffer.len() {
		exact(reader, &mut buffer[i..i + 1], start, timeout)?;
		if buffer[i] == b'\n' {
			if i == 0 || buffer[i - 1] != b'\r' {
				return Err(HttpError::Transport);
			}
			return Ok(i + 1);
		}
	}
	Err(HttpError::Transport)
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

fn headers(
	reader: &mut BufReader<TcpStream>,
	start: Instant,
	timeout: Duration,
) -> Result<(u16, Framing), HttpError> {
	let mut bytes = Vec::new();
	bytes
		.try_reserve_exact(MAX_HEADER_BYTES)
		.map_err(|_| HttpError::OutOfMemory)?;
	for _ in 0..8 {
		bytes.clear();
		while !bytes.ends_with(b"\r\n\r\n") {
			if bytes.len() == MAX_HEADER_BYTES {
				return Err(HttpError::Transport);
			}
			let mut byte = [0];
			exact(reader, &mut byte, start, timeout)?;
			bytes.push(byte[0]);
		}
		if bytes
			.windows(2)
			.position(|pair| pair == b"\r\n")
			.is_none_or(|end| end + 2 > 128)
		{
			return Err(HttpError::Transport);
		}
		let mut slots = [httparse::EMPTY_HEADER; 32];
		let mut response = httparse::Response::new(&mut slots);
		if !response
			.parse(&bytes)
			.map_err(|_| HttpError::Transport)?
			.is_complete()
		{
			return Err(HttpError::Transport);
		}
		let status = response
			.code
			.filter(|code| (100..=599).contains(code))
			.ok_or(HttpError::Transport)?;
		if status == 101 {
			return Err(HttpError::Transport);
		}
		if status < 200 {
			continue;
		}
		if matches!(status, 204 | 304) {
			return Ok((status, Framing::Empty));
		}
		let mut length = None;
		let mut chunked = false;
		for header in response.headers {
			if header.name.eq_ignore_ascii_case("content-length") {
				let value = std::str::from_utf8(header.value)
					.map_err(|_| HttpError::Transport)?
					.trim();
				if value.is_empty() || !value.bytes().all(|byte| byte.is_ascii_digit()) {
					return Err(HttpError::Transport);
				}

				let value = value.parse::<usize>().map_err(|_| HttpError::Transport)?;
				if length.is_some_and(|l| l != value) {
					return Err(HttpError::Transport);
				}
				length = Some(value);
			} else if header.name.eq_ignore_ascii_case("transfer-encoding") {
				let value = std::str::from_utf8(header.value)
					.map_err(|_| HttpError::Transport)?
					.trim();
				if !value.eq_ignore_ascii_case("chunked") || chunked {
					return Err(HttpError::Transport);
				}
				chunked = true;
			}
		}
		if chunked && length.is_some() {
			return Err(HttpError::Transport);
		}
		return Ok((
			status,
			if chunked {
				Framing::Chunked
			} else {
				length.map(Framing::Length).unwrap_or(Framing::Close)
			},
		));
	}
	Err(HttpError::Transport)
}

fn chunks(
	reader: &mut BufReader<TcpStream>,
	bytes: &mut [u8],
	start: Instant,
	timeout: Duration,
) -> Result<usize, HttpError> {
	let mut written = 0;
	let mut scratch = [0; MAX_LINE];
	loop {
		let length = line(reader, &mut scratch, start, timeout)?;
		let httparse::Status::Complete((_, chunk)) =
			httparse::parse_chunk_size(&scratch[..length]).map_err(|_| HttpError::Transport)?
		else {
			return Err(HttpError::Transport);
		};
		let chunk = usize::try_from(chunk).map_err(|_| HttpError::ResponseTooLarge)?;
		if chunk == 0 {
			let mut total = 0;
			loop {
				let length = line(reader, &mut scratch, start, timeout)?;
				total += length;
				if total > MAX_HEADER_BYTES {
					return Err(HttpError::Transport);
				}
				if length == 2 {
					return Ok(written);
				}
			}
		}
		let end = written
			.checked_add(chunk)
			.filter(|end| *end <= bytes.len())
			.ok_or(HttpError::ResponseTooLarge)?;
		exact(reader, &mut bytes[written..end], start, timeout)?;
		let mut end_of_chunk = [0; 2];
		exact(reader, &mut end_of_chunk, start, timeout)?;
		if end_of_chunk != *b"\r\n" {
			return Err(HttpError::Transport);
		}
		written = end;
	}
}

pub(super) fn get(
	url: &str,
	timeout: Duration,
	bytes: &mut [u8],
) -> Result<(u16, usize), HttpError> {
	let start = Instant::now();
	let (host, port, authority, path) = parse_url(url)?;
	let addresses = (host, port).to_socket_addrs().map_err(io_error)?;
	let mut connection = None;
	let mut last_error = HttpError::Transport;
	for address in addresses {
		match TcpStream::connect_timeout(&address, remaining(start, timeout)?) {
			Ok(socket) => {
				connection = Some(socket);
				break;
			},
			Err(error) => last_error = io_error(error),
		}
	}
	let mut socket = connection.ok_or(last_error)?;
	socket
		.set_write_timeout(Some(remaining(start, timeout)?))
		.map_err(io_error)?;
	write!(
		socket,
		"GET {}{} HTTP/1.1\r\nHost: {}\r\nConnection: close\r\nAccept: */*\r\n\r\n",
		if path.starts_with('/') { "" } else { "/" },
		path,
		authority
	)
	.map_err(io_error)?;
	remaining(start, timeout)?;
	let mut reader = BufReader::with_capacity(512, socket);
	let (status, framing) = headers(&mut reader, start, timeout)?;
	let length = match framing {
		Framing::Empty => 0,
		Framing::Length(length) => read_bounded(bytes, Some(length), |b| {
			read(&mut reader, b, start, timeout)
		})?,
		Framing::Close => read_bounded(bytes, None, |b| read(&mut reader, b, start, timeout))?,
		Framing::Chunked => chunks(&mut reader, bytes, start, timeout)?,
	};
	Ok((status, length))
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
			Ok((204, vec![]))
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
	fn unrelated_binary_header_is_accepted() {
		assert_eq!(
			request(
				b"HTTP/1.1 200 OK\r\nX-Other: \xff\r\nContent-Length: 1\r\n\r\na",
				1
			),
			Ok((200, vec![b'a']))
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
	#[test]
	fn unavailable_connection_is_bounded() {
		assert_eq!(
			io_error(io::Error::from(io::ErrorKind::ConnectionRefused)),
			HttpError::Transport
		);
		let listener = TcpListener::bind("127.0.0.1:0").unwrap();
		let addr = listener.local_addr().unwrap();
		drop(listener);
		let start = Instant::now();
		// The OS can either report refusal or expire a connection attempt.
		assert!(matches!(
			get(
				&format!("http://{addr}/"),
				Duration::from_secs(1),
				&mut [0; 8]
			),
			Err(HttpError::Transport | HttpError::Timeout)
		));
		assert!(start.elapsed() < Duration::from_secs(2));
	}
	#[test]
	fn response_deadline_does_not_require_a_helper_thread() {
		let listener = TcpListener::bind("127.0.0.1:0").unwrap();
		let addr = listener.local_addr().unwrap();
		let server = thread::spawn(move || {
			let (_stream, _) = listener.accept().unwrap();
			thread::sleep(Duration::from_millis(300));
		});
		let start = Instant::now();
		assert_eq!(
			get(
				&format!("http://{addr}/"),
				Duration::from_millis(100),
				&mut [0; 8]
			),
			Err(HttpError::Timeout)
		);
		assert!(start.elapsed() < Duration::from_secs(1));
		server.join().unwrap();
	}
}
