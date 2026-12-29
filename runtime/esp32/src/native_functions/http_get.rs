use std::time::{Duration, Instant};

use esp_idf_svc::http::{
	Method,
	client::{Configuration, EspHttpConnection, FollowRedirectsPolicy},
};
use esp_idf_sys::{ESP_ERR_HTTP_EAGAIN, ESP_ERR_TIMEOUT, EspError, esp_crt_bundle_attach};
use hotpotato_vm::{
	ScalarType,
	application::NativeJobContext,
	memory::{OwnedObject, PackedList, PackedString},
};

use super::{http_body::read_bounded, http_error::HttpError};

const MAX_TIMEOUT_MS: u64 = 60_000;

pub(crate) fn http_get(context: &mut NativeJobContext<'_>) -> Result<(), &'static str> {
	let url = context.take_string(0)?.ok_or("missing HTTP URL")?;
	let url = PackedString::detached(&url).map_err(|_| "invalid HTTP URL slot")?;
	let timeout = context.argument_word(1)?;
	let maximum = context.argument_word(2)? as usize;

	match fetch(context, url, timeout, maximum) {
		Ok((status, body)) => {
			context.set_result_word(0, 0)?;
			context.set_result_word(1, u64::from(status))?;
			context.set_result_list(2, body)
		},
		Err(error) => {
			context.set_result_word(0, 1)?;
			context.set_result_word(1, error as u64)
		},
	}
}

fn fetch(
	context: &NativeJobContext<'_>,
	url: &str,
	timeout_ms: u64,
	maximum: usize,
) -> Result<(u16, OwnedObject), HttpError> {
	let Some(authority) = url
		.strip_prefix("https://")
		.or_else(|| url.strip_prefix("http://"))
	else {
		return Err(HttpError::InvalidRequest);
	};
	let host = authority.split(['/', '?', '#']).next().unwrap_or_default();
	if host.is_empty()
		|| host.contains('@')
		|| url
			.bytes()
			.any(|byte| byte.is_ascii_control() || byte.is_ascii_whitespace())
		|| !(1..=MAX_TIMEOUT_MS).contains(&timeout_ms)
	{
		return Err(HttpError::InvalidRequest);
	}

	// Reserve the caller's full response budget before sending anything.
	let mut body = context
		.allocate_list(&[ScalarType::U8], maximum)
		.map_err(|_| HttpError::OutOfMemory)?;
	let timeout = Duration::from_millis(timeout_ms);
	let start = Instant::now();
	let mut connection = EspHttpConnection::new(&Configuration {
		timeout: Some(timeout),
		follow_redirects_policy: FollowRedirectsPolicy::FollowNone,
		crt_bundle_attach: Some(esp_crt_bundle_attach),
		..Default::default()
	})
	.map_err(transport_error)?;
	connection
		.initiate_request(Method::Get, url, &[])
		.map_err(transport_error)?;
	check_deadline(start, timeout)?;
	connection.initiate_response().map_err(transport_error)?;
	check_deadline(start, timeout)?;
	let status = connection.status();
	if !(100..=599).contains(&status) {
		return Err(HttpError::Transport);
	}

	let expected = if matches!(status, 100..=199 | 204 | 304) {
		Some(0)
	} else {
		connection
			.header("Content-Length")
			.and_then(|value| value.parse::<usize>().ok())
	};
	let bytes = PackedList::detached_u8_mut(&mut body).map_err(|_| HttpError::Transport)?;
	let length = read_bounded(bytes, expected, |buffer| {
		check_deadline(start, timeout)?;
		let count = connection.read(buffer).map_err(transport_error)?;
		check_deadline(start, timeout)?;

		Ok(count)
	})?;

	PackedList::truncate_detached_u8(&mut body, length).map_err(|_| HttpError::Transport)?;

	Ok((status, body))
}

fn check_deadline(start: Instant, timeout: Duration) -> Result<(), HttpError> {
	if start.elapsed() >= timeout {
		Err(HttpError::Timeout)
	} else {
		Ok(())
	}
}

fn transport_error(error: EspError) -> HttpError {
	match error.code() {
		ESP_ERR_HTTP_EAGAIN | ESP_ERR_TIMEOUT => HttpError::Timeout,
		_ => HttpError::Transport,
	}
}
