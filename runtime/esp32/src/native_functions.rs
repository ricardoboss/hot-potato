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
