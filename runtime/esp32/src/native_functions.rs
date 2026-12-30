mod display;
mod http_body;
mod http_error;
mod http_framing;
mod http_get;
mod http_header_block;
mod http_header_error;
mod http_headers;
mod http_request;
mod http_send;
mod http_transport;

pub(crate) use display::*;
pub(crate) use http_get::http_get;
pub(crate) use http_headers::*;
pub(crate) use http_send::http_send;

pub(crate) fn wifi_is_connected(
	_: Option<&mut hotpotato_vm::NativeContext<'_>>,
	_: &[u64],
	results: &mut [u64],
) -> Result<(), &'static str> {
	results[0] = u64::from(crate::wifi::connected());

	Ok(())
}

pub(crate) fn utc_now_milliseconds(
	_: Option<&mut hotpotato_vm::NativeContext<'_>>,
	_: &[u64],
	results: &mut [u64],
) -> Result<(), &'static str> {
	match crate::clock::utc_milliseconds() {
		Some(value) => {
			results[0] = 0;
			results[1] = value;
		},
		None => {
			results[0] = 1;
			results[1] = 0;
		},
	}

	Ok(())
}

pub(crate) fn ntp_configuration_revision(
	_: Option<&mut hotpotato_vm::NativeContext<'_>>,
	_: &[u64],
	results: &mut [u64],
) -> Result<(), &'static str> {
	results[0] = u64::from(crate::clock::configuration_revision());

	Ok(())
}

pub(crate) fn ntp_server_name(
	context: &mut hotpotato_vm::NativeValueContext<'_>,
) -> Result<(), &'static str> {
	let name = crate::clock::with_server_name(|name| context.allocate_string(name));
	match name {
		Some(Ok(value)) => {
			context.set_result_word(0, 0)?;
			context.set_result_string(2, value)
		},
		Some(Err(_)) => {
			context.set_result_word(0, 1)?;
			context.set_result_word(1, 1)
		},
		None => {
			context.set_result_word(0, 1)?;
			context.set_result_word(1, 0)
		},
	}
}

pub(crate) fn local_offset_minutes(
	_: Option<&mut hotpotato_vm::NativeContext<'_>>,
	_: &[u64],
	results: &mut [u64],
) -> Result<(), &'static str> {
	results[0] = i64::from(crate::clock::offset_minutes()) as u64;

	Ok(())
}
