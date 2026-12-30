use std::time::Duration;

/// A single buffered HTTP/1.1 request; the socket is never shared with another request.
pub(super) struct HttpRequest<'a> {
	pub(super) method: &'a str,
	pub(super) url: &'a str,
	pub(super) headers: &'a [u8],
	pub(super) body: Option<&'a [u8]>,
	pub(super) timeout: Duration,
}
