use super::http_error::HttpError;

/// Read into the reserved body allocation. Probe one byte at the limit to distinguish
/// an exact-length response from an oversized response with no Content-Length.
pub(super) fn read_bounded(
	bytes: &mut [u8],
	expected: Option<usize>,
	mut read: impl FnMut(&mut [u8]) -> Result<usize, HttpError>,
) -> Result<usize, HttpError> {
	if expected.is_some_and(|length| length > bytes.len()) {
		return Err(HttpError::ResponseTooLarge);
	}

	let end = expected.unwrap_or(bytes.len());
	let mut length = 0;
	while length < end {
		let count = read(&mut bytes[length..end])?;
		if count > end - length {
			return Err(HttpError::Transport);
		}
		if count == 0 {
			break;
		}

		length += count;
	}

	if expected.is_some_and(|expected| expected != length) {
		return Err(HttpError::Transport);
	}
	if expected.is_none() && length == bytes.len() && read(&mut [0])? != 0 {
		return Err(HttpError::ResponseTooLarge);
	}

	Ok(length)
}
