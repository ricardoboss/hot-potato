use crate::{NativeValueContext, ScalarType, memory::PackedList};

pub(crate) fn bytes_create(context: &mut NativeValueContext<'_>) -> Result<(), &'static str> {
	let length = context.argument_word(0)? as usize;
	let value = context.argument_word(1)? as u8;
	match context.allocate_list(&[ScalarType::U8], length) {
		Ok(mut list) => {
			PackedList::detached_u8_mut(&mut list)
				.map_err(|error| error.message())?
				.fill(value);
			context.set_result_word(0, 0)?;
			context.set_result_list(2, list)
		},
		Err(_) => {
			context.set_result_word(0, 1)?;
			context.set_result_word(1, 0)
		},
	}
}

pub(crate) fn bytes_fill(context: &mut NativeValueContext<'_>) -> Result<(), &'static str> {
	let start = context.argument_word(1)? as usize;
	let length = context.argument_word(2)? as usize;
	let value = context.argument_word(3)? as u8;
	let end = start.checked_add(length).ok_or("byte range overflow")?;
	let bytes = context
		.bytes_mut(0)
		.map_err(|error| error.message())?
		.ok_or("missing byte buffer")?;
	bytes
		.get_mut(start..end)
		.ok_or("byte range out of bounds")?
		.fill(value);

	Ok(())
}

pub(crate) fn bytes_set_masked(context: &mut NativeValueContext<'_>) -> Result<(), &'static str> {
	let index = context.argument_word(1)? as usize;
	let mask = context.argument_word(2)? as u8;
	let value = context.argument_word(3)? as u8;
	let bytes = context
		.bytes_mut(0)
		.map_err(|error| error.message())?
		.ok_or("missing byte buffer")?;
	let byte = bytes.get_mut(index).ok_or("byte index out of bounds")?;
	*byte = (*byte & !mask) | (value & mask);

	Ok(())
}

pub(crate) fn string_byte_at(context: &mut NativeValueContext<'_>) -> Result<(), &'static str> {
	let index = context.argument_word(1)? as usize;
	let text = context
		.string(0)
		.map_err(|error| error.message())?
		.ok_or("missing string")?;
	let byte = *text
		.as_bytes()
		.get(index)
		.ok_or("string byte index out of bounds")?;
	context.set_result_word(0, byte.into())
}
