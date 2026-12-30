use hotpotato_vm::{
	NativeValueContext, ScalarType,
	memory::{PackedList, PackedString},
};

use super::{http_header_block, http_header_error::HttpHeaderError};

fn result(
	context: &mut NativeValueContext<'_>,
	error: Option<HttpHeaderError>,
) -> Result<(), &'static str> {
	context.set_result_word(0, u64::from(error.is_some()))?;
	context.set_result_word(1, error.map_or(0, |error| error as u64))
}

pub(crate) fn http_headers_create(
	context: &mut NativeValueContext<'_>,
) -> Result<(), &'static str> {
	match context.allocate_list(&[ScalarType::U8], 0) {
		Ok(list) => {
			result(context, None)?;
			context.set_result_list(2, list)
		},
		Err(_) => result(context, Some(HttpHeaderError::OutOfMemory)),
	}
}

fn add(
	context: &mut NativeValueContext<'_>,
	name: &[u8],
	value: &[u8],
) -> Result<(), HttpHeaderError> {
	if !http_header_block::token(name) || !http_header_block::value(value) {
		return Err(HttpHeaderError::InvalidHeader);
	}
	let bytes = context
		.bytes(0)
		.map_err(|_| HttpHeaderError::InvalidHeader)?
		.ok_or(HttpHeaderError::InvalidHeader)?;
	let mut count = 0;
	http_header_block::visit(bytes, |_, _| {
		count += 1;
		Ok(())
	})
	.map_err(|_| HttpHeaderError::InvalidHeader)?;
	if count >= http_header_block::MAX_HEADER_FIELDS
		|| bytes
			.len()
			.checked_add(4 + name.len() + value.len())
			.is_none_or(|length| length > http_header_block::MAX_HEADER_BYTES)
	{
		return Err(HttpHeaderError::LimitExceeded);
	}
	let name_length = u16::try_from(name.len())
		.map_err(|_| HttpHeaderError::InvalidHeader)?
		.to_le_bytes();
	let value_length = u16::try_from(value.len())
		.map_err(|_| HttpHeaderError::InvalidHeader)?
		.to_le_bytes();
	context
		.append_bytes(0, &[&name_length, &value_length, name, value])
		.map_err(|_| HttpHeaderError::OutOfMemory)
}

pub(crate) fn http_headers_add(context: &mut NativeValueContext<'_>) -> Result<(), &'static str> {
	let name = context
		.take_string(1)
		.map_err(|_| "invalid header name")?
		.ok_or("missing header name")?;
	let value = context
		.take_string(2)
		.map_err(|_| "invalid header value")?
		.ok_or("missing header value")?;
	let name = PackedString::detached(&name).map_err(|_| "invalid header name")?;
	let value = PackedString::detached(&value).map_err(|_| "invalid header value")?;
	let error = add(context, name.as_bytes(), value.as_bytes()).err();

	result(context, error)
}

pub(crate) fn http_headers_add_bytes(
	context: &mut NativeValueContext<'_>,
) -> Result<(), &'static str> {
	let name = context
		.take_string(1)
		.map_err(|_| "invalid header name")?
		.ok_or("missing header name")?;
	let value = context
		.take_list(2)
		.map_err(|_| "invalid header value")?
		.ok_or("missing header value")?;
	let name = PackedString::detached(&name).map_err(|_| "invalid header name")?;
	let value = PackedList::detached_u8(&value).map_err(|_| "invalid header value")?;
	let error = add(context, name.as_bytes(), value).err();

	result(context, error)
}

pub(crate) fn http_headers_count(context: &mut NativeValueContext<'_>) -> Result<(), &'static str> {
	let bytes = context
		.bytes(0)
		.map_err(|_| "invalid headers")?
		.ok_or("missing headers")?;
	let mut count = 0;
	http_header_block::visit(bytes, |_, _| {
		count += 1;
		Ok(())
	})
	.map_err(|_| "invalid headers")?;
	context.set_result_word(0, count)
}

fn field(context: &mut NativeValueContext<'_>, index: Option<usize>) -> Result<(), &'static str> {
	let selection = {
		let bytes = context
			.bytes(0)
			.map_err(|_| "invalid headers")?
			.ok_or("missing headers")?;
		let query = if index.is_none() {
			Some(
				context
					.string(1)
					.map_err(|_| "invalid header name")?
					.ok_or("missing header name")?,
			)
		} else {
			None
		};
		let mut selected = None;
		let mut position = 0;
		let mut offset = 0;
		http_header_block::visit(bytes, |name, value| {
			let name_start = offset + 4;
			let value_start = name_start + name.len();
			let end = value_start + value.len();
			if selected.is_none()
				&& (index == Some(position)
					|| query.is_some_and(|query| name.eq_ignore_ascii_case(query.as_bytes())))
			{
				selected = Some((name_start..value_start, value_start..end));
			}
			position += 1;
			offset = end;

			Ok(())
		})
		.map_err(|_| "invalid headers")?;
		selected
	};
	let Some((name, value)) = selection else {
		return result(context, Some(HttpHeaderError::NotFound));
	};
	let name = match context.copy_utf8(0, name) {
		Ok(name) => name,
		Err(_) => return result(context, Some(HttpHeaderError::OutOfMemory)),
	};
	let value = match context.copy_bytes(0, value) {
		Ok(value) => value,
		Err(_) => return result(context, Some(HttpHeaderError::OutOfMemory)),
	};

	result(context, None)?;
	context.set_result_list(2, value)?;
	context.set_result_string(3, name)
}

pub(crate) fn http_headers_at(context: &mut NativeValueContext<'_>) -> Result<(), &'static str> {
	let index = context.argument_word(1)? as usize;
	field(context, Some(index))
}

pub(crate) fn http_headers_find(context: &mut NativeValueContext<'_>) -> Result<(), &'static str> {
	field(context, None)
}
