use std::time::Duration;

use hotpotato_vm::{
	ScalarType,
	application::NativeJobContext,
	memory::{OwnedObject, PackedList, PackedString},
};

use super::{http_error::HttpError, http_header_block, http_request::HttpRequest, http_transport};

pub(crate) fn http_send(context: &mut NativeJobContext<'_>) -> Result<(), &'static str> {
	let method = context.argument_word(0)?;
	let extension = context.take_string(1)?;
	let url = context.take_string(2)?.ok_or("missing HTTP URL")?;
	let headers = context.take_list(3)?.ok_or("missing HTTP headers")?;
	let body_kind = context.argument_word(4)?;
	let body = context.take_list(5)?;
	let timeout = context.argument_word(6)?;
	let header_limit = context.argument_word(7)? as usize;
	let body_limit = context.argument_word(8)? as usize;

	let request = || {
		let method = match (method, extension.as_ref()) {
			(0, None) => "GET",
			(1, None) => "HEAD",
			(2, None) => "POST",
			(3, None) => "PUT",
			(4, None) => "PATCH",
			(5, None) => "DELETE",
			(6, None) => "OPTIONS",
			(7, None) => "TRACE",
			(8, Some(extension)) => {
				PackedString::detached(extension).map_err(|_| HttpError::InvalidRequest)?
			},
			_ => return Err(HttpError::InvalidRequest),
		};
		let body = match (body_kind, body.as_ref()) {
			(0, None) => None,
			(1, Some(body)) => {
				Some(PackedList::detached_u8(body).map_err(|_| HttpError::InvalidRequest)?)
			},
			_ => return Err(HttpError::InvalidRequest),
		};
		if !(1..=60).contains(&timeout) || header_limit > http_header_block::MAX_HEADER_BYTES {
			return Err(HttpError::InvalidRequest);
		}
		let url = PackedString::detached(&url).map_err(|_| HttpError::InvalidRequest)?;
		let headers = PackedList::detached_u8(&headers).map_err(|_| HttpError::InvalidRequest)?;

		Ok(HttpRequest {
			method,
			url,
			headers,
			body,
			timeout: Duration::from_secs(timeout),
		})
	};
	match request().and_then(|request| send(context, request, header_limit, body_limit)) {
		Ok((status, headers, body)) => {
			context.set_result_word(0, 0)?;
			context.set_result_word(1, u64::from(status))?;
			context.set_result_list(2, headers)?;
			context.set_result_list(3, body)
		},
		Err(error) => {
			context.set_result_word(0, 1)?;
			context.set_result_word(1, error as u64)
		},
	}
}

fn send(
	context: &NativeJobContext<'_>,
	request: HttpRequest<'_>,
	header_limit: usize,
	body_limit: usize,
) -> Result<(u16, OwnedObject, OwnedObject), HttpError> {
	http_transport::validate_url(request.url)?;
	let mut headers = context
		.allocate_list(&[ScalarType::U8], header_limit)
		.map_err(|_| HttpError::OutOfMemory)?;
	let mut body = context
		.allocate_list(&[ScalarType::U8], body_limit)
		.map_err(|_| HttpError::OutOfMemory)?;
	let (status, body_length, header_length) = http_transport::send(
		request,
		PackedList::detached_u8_mut(&mut body).map_err(|_| HttpError::Transport)?,
		Some(PackedList::detached_u8_mut(&mut headers).map_err(|_| HttpError::Transport)?),
	)?;
	PackedList::truncate_detached_u8(&mut headers, header_length)
		.map_err(|_| HttpError::Transport)?;
	PackedList::truncate_detached_u8(&mut body, body_length).map_err(|_| HttpError::Transport)?;

	Ok((status, headers, body))
}
