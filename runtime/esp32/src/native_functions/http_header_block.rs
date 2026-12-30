use super::http_error::HttpError;

pub(super) const MAX_HEADER_BYTES: usize = 4096;
pub(super) const MAX_HEADER_FIELDS: usize = 32;

pub(super) fn token(bytes: &[u8]) -> bool {
	!bytes.is_empty()
		&& bytes
			.iter()
			.all(|byte| byte.is_ascii_alphanumeric() || b"!#$%&'*+-.^_\x60|~".contains(byte))
}

pub(super) fn value(bytes: &[u8]) -> bool {
	bytes
		.iter()
		.all(|&byte| byte == b'\t' || (byte >= b' ' && byte != 0x7f))
}

/// An internal sequence of length-prefixed name/value pairs.
pub(super) fn visit(
	mut bytes: &[u8],
	mut field: impl FnMut(&[u8], &[u8]) -> Result<(), HttpError>,
) -> Result<(), HttpError> {
	if bytes.len() > MAX_HEADER_BYTES {
		return Err(HttpError::InvalidRequest);
	}

	let mut count = 0;
	while !bytes.is_empty() {
		let lengths = bytes.get(..4).ok_or(HttpError::InvalidRequest)?;
		let name_size = usize::from(u16::from_le_bytes([lengths[0], lengths[1]]));
		let value_size = usize::from(u16::from_le_bytes([lengths[2], lengths[3]]));
		let end = 4 + name_size + value_size;
		let name = bytes
			.get(4..4 + name_size)
			.ok_or(HttpError::InvalidRequest)?;
		let contents = bytes
			.get(4 + name_size..end)
			.ok_or(HttpError::InvalidRequest)?;
		count += 1;

		if count > MAX_HEADER_FIELDS || !token(name) || !value(contents) {
			return Err(HttpError::InvalidRequest);
		}

		field(name, contents)?;
		bytes = &bytes[end..];
	}

	Ok(())
}

pub(super) fn append(
	output: &mut [u8],
	used: &mut usize,
	name: &[u8],
	contents: &[u8],
) -> Result<(), HttpError> {
	let name_size = u16::try_from(name.len()).map_err(|_| HttpError::ResponseTooLarge)?;
	let value_size = u16::try_from(contents.len()).map_err(|_| HttpError::ResponseTooLarge)?;
	let end = used
		.checked_add(4 + name.len() + contents.len())
		.filter(|end| *end <= MAX_HEADER_BYTES)
		.ok_or(HttpError::ResponseTooLarge)?;
	let slot = output
		.get_mut(*used..end)
		.ok_or(HttpError::ResponseTooLarge)?;
	slot[..2].copy_from_slice(&name_size.to_le_bytes());
	slot[2..4].copy_from_slice(&value_size.to_le_bytes());
	slot[4..4 + name.len()].copy_from_slice(name);
	slot[4 + name.len()..].copy_from_slice(contents);
	*used = end;

	Ok(())
}
