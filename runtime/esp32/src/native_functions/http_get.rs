use std::time::Duration;

use hotpotato_vm::{
	ScalarType,
	application::NativeJobContext,
	memory::{OwnedObject, PackedList, PackedString},
};

use super::{http_error::HttpError, http_transport};

const MAX_TIMEOUT_SECONDS: u64 = 60;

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
	timeout_seconds: u64,
	maximum: usize,
) -> Result<(u16, OwnedObject), HttpError> {
	if !(1..=MAX_TIMEOUT_SECONDS).contains(&timeout_seconds) {
		return Err(HttpError::InvalidRequest);
	}
	http_transport::validate_url(url)?;

	// Reserve the caller's full response budget before sending anything.
	let mut body = context
		.allocate_list(&[ScalarType::U8], maximum)
		.map_err(|_| HttpError::OutOfMemory)?;
	let bytes = PackedList::detached_u8_mut(&mut body).map_err(|_| HttpError::Transport)?;
	let (status, length) = http_transport::get(url, Duration::from_secs(timeout_seconds), bytes)?;
	PackedList::truncate_detached_u8(&mut body, length).map_err(|_| HttpError::Transport)?;
	Ok((status, body))
}
