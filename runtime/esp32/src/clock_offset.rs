pub(crate) fn valid_offset(minutes: i16) -> bool {
	(-1439..=1439).contains(&minutes)
}

pub(crate) fn decode_offset(payload: &[u8]) -> Result<i16, &'static str> {
	let bytes: [u8; 2] = payload.try_into().map_err(|_| "invalid local UTC offset")?;
	let minutes = i16::from_le_bytes(bytes);
	if !valid_offset(minutes) {
		return Err("local UTC offset must be between -23:59 and +23:59");
	}

	Ok(minutes)
}

pub(crate) fn format_offset(minutes: i16) -> String {
	let sign = if minutes < 0 { '-' } else { '+' };
	let absolute = minutes.unsigned_abs();

	format!("{sign}{:02}:{:02}", absolute / 60, absolute % 60)
}

#[cfg(test)]
mod tests {
	use super::*;

	#[test]
	fn signed_offset_encoding_and_range() {
		for (minutes, text) in [
			(0, "+00:00"),
			(60, "+01:00"),
			(-330, "-05:30"),
			(1439, "+23:59"),
			(-1439, "-23:59"),
		] {
			assert_eq!(decode_offset(&i16::to_le_bytes(minutes)), Ok(minutes));
			assert_eq!(format_offset(minutes), text);
		}
		assert!(decode_offset(&[]).is_err());
		assert!(decode_offset(&[1, 2, 3]).is_err());
		assert!(decode_offset(&1440i16.to_le_bytes()).is_err());
		assert!(decode_offset(&(-1440i16).to_le_bytes()).is_err());
	}
}
