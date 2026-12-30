use super::error::Error;

pub(super) const NATIVE_WIDTH: usize = 128;
pub(super) const VISIBLE_WIDTH: usize = 122;
pub(super) const HEIGHT: usize = 250;
pub(super) const FRAME_BYTES: usize = NATIVE_WIDTH / 8 * HEIGHT;

pub(super) fn frame(pattern: u8) -> Result<Vec<u8>, Error> {
	if pattern > 3 {
		return Err(Error::InvalidPattern);
	}
	let mut bytes = Vec::new();
	bytes
		.try_reserve_exact(FRAME_BYTES)
		.map_err(|_| Error::OutOfMemory)?;
	bytes.resize(FRAME_BYTES, 0xff);
	fill(pattern, &mut bytes)?;

	Ok(bytes)
}

pub(super) fn fill(pattern: u8, bytes: &mut [u8]) -> Result<(), Error> {
	if pattern > 3 || bytes.len() != FRAME_BYTES {
		return Err(Error::InvalidPattern);
	}
	bytes.fill(0xff);

	// Logical landscape coordinates; preserve the six off-panel source lines as white.
	for y in 0..VISIBLE_WIDTH {
		for x in 0..HEIGHT {
			let black = match pattern {
				0 => {
					let border = x == 0 || y == 0 || x == HEIGHT - 1 || y == VISIBLE_WIDTH - 1;
					let top_left = (8..24).contains(&x) && (8..24).contains(&y);
					let top_right = (218..242).contains(&x) && (8..32).contains(&y) && x % 8 < 3;
					let bottom_left = (8..36).contains(&x) && (102..106).contains(&y);
					let bottom_right = (224..242).contains(&x)
						&& (96..114).contains(&y)
						&& (x == 224 || x == 241 || y == 96 || y == 113);
					border || top_left || top_right || bottom_left || bottom_right
				},
				1 => (x / 20 + y / 20) % 2 == 0,
				2 => (116..134).contains(&x) && (52..70).contains(&y),
				3 => (146..164).contains(&x) && (52..70).contains(&y),
				_ => unreachable!(),
			};
			if black {
				let native_x = VISIBLE_WIDTH - 1 - y;
				let offset = x * (NATIVE_WIDTH / 8) + native_x / 8;
				bytes[offset] &= !(0x80 >> (native_x % 8));
			}
		}
	}

	Ok(())
}
