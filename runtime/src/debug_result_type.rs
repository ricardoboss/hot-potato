use alloc::{boxed::Box, string::String, vec::Vec};
use core::fmt::Write;

use crate::{
	ScalarType,
	bytecode::Reader,
	debug_result_kind::DebugResultKind,
	debug_text::DebugText,
	memory::{ObjectHandle, ObjectStore, ObjectStoreError, PackedList, PackedString, TEMP_OWNER},
};

const SCALAR: u8 = 0;
const STRUCTURE: u8 = 1;
const ENUMERATION: u8 = 2;
const LIST: u8 = 3;
const ARRAY: u8 = 4;
const MAX_DEPTH: usize = 8;
const INVALID: &str = "invalid debug result type";
const INVALID_VALUE: &str = "invalid debug result value";
const OUTPUT_LIMIT: &str = "debug result output limit exceeded";

pub(crate) struct DebugResultType<'a> {
	layout: Vec<ScalarType>,
	kind: DebugResultKind<'a>,
}

impl<'a> DebugResultType<'a> {
	pub(crate) fn parse(bytes: &'a [u8]) -> Result<Self, &'static str> {
		let mut reader = Reader::at(bytes, 0);
		let result = Self::read(&mut reader, 0)?;
		if reader.offset() != bytes.len() {
			return Err(INVALID);
		}

		Ok(result)
	}

	pub(crate) fn layout(&self) -> &[ScalarType] {
		&self.layout
	}

	fn read(reader: &mut Reader<'a>, depth: usize) -> Result<Self, &'static str> {
		if depth >= MAX_DEPTH {
			return Err(INVALID);
		}

		let word_count = usize::from(reader.u16()?);
		let mut layout = Vec::new();
		let raw = reader.take(word_count)?;
		layout
			.try_reserve_exact(word_count)
			.map_err(|_| "out of memory")?;
		for &word in raw {
			let kind = ScalarType::try_from(word)?;
			if kind == ScalarType::Void {
				return Err(INVALID);
			}

			layout.push(kind);
		}

		let kind = match reader.u8()? {
			SCALAR => {
				if !matches!(
					layout.as_slice(),
					[] | [ScalarType::Bool | ScalarType::StringHandle]
				) && !matches!(layout.as_slice(), [kind] if kind.is_integer())
				{
					return Err(INVALID);
				}

				DebugResultKind::Scalar
			},
			STRUCTURE => {
				let name = reader.name()?;
				let count = reader.u16()?;
				let mut fields = Vec::new();
				let mut cursor = 0;
				for _ in 0..count {
					let name = reader.name()?;
					let field = Self::read(reader, depth + 1)?;
					let end = cursor + field.layout.len();
					if layout.get(cursor..end) != Some(field.layout.as_slice()) {
						return Err(INVALID);
					}

					fields.try_reserve(1).map_err(|_| "out of memory")?;
					fields.push((name, field));
					cursor = end;
				}

				if cursor != layout.len() {
					return Err(INVALID);
				}

				DebugResultKind::Structure(name, fields)
			},
			ENUMERATION => {
				let tag_type = layout
					.first()
					.filter(|kind| kind.is_integer())
					.ok_or(INVALID)?;
				let count = reader.u16()?;
				let mut cases = Vec::new();
				let mut max_bytes = 0;
				let mut max_lists = 0;
				let mut max_strings = 0;
				for _ in 0..count {
					let tag = reader.u32()?;
					let name = reader.name()?;
					if !tag_type.valid_bits(u64::from(tag))
						|| cases.iter().any(|(previous, _, _)| *previous == tag)
					{
						return Err(INVALID);
					}

					let fields = reader.u16()?;
					let mut payload = Vec::new();
					let (mut bytes, mut lists, mut strings) = (0usize, 0usize, 0usize);
					for _ in 0..fields {
						let field = Self::read(reader, depth + 1)?;
						for &kind in &field.layout {
							match kind.optional_handle() {
								ScalarType::OptionalListHandle => lists += 1,
								ScalarType::OptionalStringHandle => strings += 1,
								_ => bytes += kind.storage_width(),
							}
						}

						payload.try_reserve(1).map_err(|_| "out of memory")?;
						payload.push(field);
					}

					max_bytes = max_bytes.max(bytes);
					max_lists = max_lists.max(lists);
					max_strings = max_strings.max(strings);
					cases.try_reserve(1).map_err(|_| "out of memory")?;
					cases.push((tag, name, payload));
				}

				let mut words = layout[1..].iter().copied();
				for (kind, width) in [
					(ScalarType::U64, 8),
					(ScalarType::U32, 4),
					(ScalarType::U16, 2),
					(ScalarType::U8, 1),
				] {
					for _ in 0..max_bytes / width {
						if words.next() != Some(kind) {
							return Err(INVALID);
						}
					}

					max_bytes %= width;
				}

				for (kind, count) in [
					(ScalarType::OptionalListHandle, max_lists),
					(ScalarType::OptionalStringHandle, max_strings),
				] {
					for _ in 0..count {
						if words.next() != Some(kind) {
							return Err(INVALID);
						}
					}
				}

				if cases.is_empty() || words.next().is_some() {
					return Err(INVALID);
				}

				DebugResultKind::Enumeration(cases)
			},
			LIST => {
				let element = Self::read(reader, depth + 1)?;
				if layout != [ScalarType::ListHandle]
					|| element.layout.is_empty()
					|| element
						.layout
						.iter()
						.any(|kind| !(kind.is_integer() || *kind == ScalarType::Bool))
				{
					return Err(INVALID);
				}

				DebugResultKind::List(Box::new(element))
			},
			ARRAY => {
				let length = usize::from(reader.u16()?);
				let element = Self::read(reader, depth + 1)?;
				let width = element.layout.len();

				if length.checked_mul(width) != Some(layout.len())
					|| (width != 0
						&& !layout
							.chunks_exact(width)
							.all(|words| words == element.layout))
				{
					return Err(INVALID);
				}

				DebugResultKind::Array(length, Box::new(element))
			},

			_ => return Err(INVALID),
		};

		Ok(Self { layout, kind })
	}

	pub(crate) fn format(
		&self,
		words: &[u64],
		store: &ObjectStore,
	) -> Result<String, &'static str> {
		let mut output = DebugText::new();
		self.write(words, store, &mut output)?;

		Ok(output.finish())
	}

	fn write(
		&self,
		words: &[u64],
		store: &ObjectStore,
		output: &mut DebugText,
	) -> Result<(), &'static str> {
		if words.len() != self.layout.len()
			|| self
				.layout
				.iter()
				.zip(words)
				.any(|(kind, &bits)| !kind.valid_bits(bits))
		{
			return Err(INVALID_VALUE);
		}

		let write_error = |_| OUTPUT_LIMIT;
		match &self.kind {
			DebugResultKind::Scalar => {
				let Some(&value) = words.first() else {
					return Ok(());
				};
				match self.layout[0] {
					ScalarType::Bool => write!(output, "{}", value != 0),
					ScalarType::StringHandle => {
						let text =
							PackedString::read(store, ObjectHandle::from_bits(value), TEMP_OWNER)
								.map_err(ObjectStoreError::message)?;
						write!(output, "{text:?}")
					},
					kind if kind.is_signed() => write!(output, "{}", value as i64),
					_ => write!(output, "{value}"),
				}
				.map_err(write_error)?;
			},
			DebugResultKind::Structure(name, fields) => {
				if fields.is_empty() {
					return write!(output, "{name} {{}}").map_err(write_error);
				}

				write!(output, "{name} {{ ").map_err(write_error)?;
				let mut cursor = 0;
				for (index, (name, field)) in fields.iter().enumerate() {
					if index != 0 {
						output.write_str(", ").map_err(write_error)?;
					}

					write!(output, "{name}: ").map_err(write_error)?;
					let end = cursor + field.layout.len();
					field.write(&words[cursor..end], store, output)?;
					cursor = end;
				}

				output.write_str(" }").map_err(write_error)?;
			},
			DebugResultKind::Enumeration(cases) => {
				let (_, name, payload) = cases
					.iter()
					.find(|(tag, _, _)| u64::from(*tag) == words[0])
					.ok_or(INVALID_VALUE)?;
				output.write_str(name).map_err(write_error)?;
				if payload.is_empty() {
					return Ok(());
				}

				output.write_str("(").map_err(write_error)?;
				let mut scalar_bytes = Vec::new();
				let mut list_handles = words
					.iter()
					.zip(&self.layout)
					.filter(|(_, ty)| **ty == ScalarType::OptionalListHandle)
					.map(|(&bits, _)| bits);
				let mut string_handles = words
					.iter()
					.zip(&self.layout)
					.filter(|(_, ty)| **ty == ScalarType::OptionalStringHandle)
					.map(|(&bits, _)| bits);
				for (&word, &kind) in words[1..].iter().zip(&self.layout[1..]) {
					if !kind.is_owned_handle_slot() {
						let width = kind.storage_width();
						scalar_bytes
							.try_reserve(width)
							.map_err(|_| "out of memory")?;
						scalar_bytes.extend_from_slice(&word.to_le_bytes()[..width]);
					}
				}

				let mut scalar_cursor = 0;
				for (index, field) in payload.iter().enumerate() {
					if index != 0 {
						output.write_str(", ").map_err(write_error)?;
					}

					let mut value = Vec::new();
					value
						.try_reserve_exact(field.layout.len())
						.map_err(|_| "out of memory")?;
					for &kind in &field.layout {
						let bits = match kind.optional_handle() {
							ScalarType::OptionalListHandle => {
								list_handles.next().ok_or(INVALID_VALUE)?
							},
							ScalarType::OptionalStringHandle => {
								string_handles.next().ok_or(INVALID_VALUE)?
							},
							_ => {
								let end = scalar_cursor + kind.storage_width();
								let bits = kind.read_packed(
									scalar_bytes.get(scalar_cursor..end).ok_or(INVALID_VALUE)?,
								)?;
								scalar_cursor = end;
								bits
							},
						};
						value.push(bits);
					}

					field.write(&value, store, output)?;
				}

				output.write_str(")").map_err(write_error)?;
			},
			DebugResultKind::Array(length, element) => {
				let width = element.layout.len();
				output.write_str("[").map_err(write_error)?;
				for index in 0..*length {
					if index != 0 {
						output.write_str(", ").map_err(write_error)?;
					}

					let start = index * width;
					element.write(&words[start..start + width], store, output)?;
				}
				output.write_str("]").map_err(write_error)?;
			},

			DebugResultKind::List(element) => {
				let handle = ObjectHandle::from_bits(words[0]);
				let count = PackedList::len(store, handle, TEMP_OWNER, &element.layout)
					.map_err(ObjectStoreError::message)?;
				let mut value = Vec::new();
				value
					.try_reserve_exact(element.layout.len())
					.map_err(|_| "out of memory")?;
				value.resize(element.layout.len(), 0);
				output.write_str("[").map_err(write_error)?;
				for index in 0..count {
					if index != 0 {
						output.write_str(", ").map_err(write_error)?;
					}

					PackedList::get(
						store,
						handle,
						TEMP_OWNER,
						&element.layout,
						index,
						&mut value,
					)
					.map_err(ObjectStoreError::message)?;
					element.write(&value, store, output)?;
				}

				output.write_str("]").map_err(write_error)?;
			},
		}

		Ok(())
	}
}
