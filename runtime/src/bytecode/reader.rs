use crate::ScalarType;

pub(crate) struct Reader<'a> {
	data: &'a [u8],
	offset: usize,
}

impl<'a> Reader<'a> {
	pub(crate) fn at(data: &'a [u8], offset: usize) -> Self {
		Self { data, offset }
	}

	pub(crate) fn offset(&self) -> usize {
		self.offset
	}

	pub(crate) fn take(&mut self, length: usize) -> Result<&'a [u8], &'static str> {
		let end = self
			.offset
			.checked_add(length)
			.ok_or("truncated bytecode")?;
		let bytes = self
			.data
			.get(self.offset..end)
			.ok_or("truncated bytecode")?;
		self.offset = end;

		Ok(bytes)
	}

	pub(crate) fn range(&mut self, length: usize) -> Result<core::ops::Range<usize>, &'static str> {
		let start = self.offset;
		self.take(length)?;

		Ok(start..self.offset)
	}

	fn array<const N: usize>(&mut self) -> Result<[u8; N], &'static str> {
		self.take(N)?.try_into().map_err(|_| "truncated bytecode")
	}

	pub(crate) fn u8(&mut self) -> Result<u8, &'static str> {
		Ok(self.array::<1>()?[0])
	}

	pub(crate) fn u16(&mut self) -> Result<u16, &'static str> {
		Ok(u16::from_le_bytes(self.array()?))
	}

	pub(crate) fn u32(&mut self) -> Result<u32, &'static str> {
		Ok(u32::from_le_bytes(self.array()?))
	}

	pub(crate) fn u64(&mut self) -> Result<u64, &'static str> {
		Ok(u64::from_le_bytes(self.array()?))
	}

	pub(crate) fn name(&mut self) -> Result<&'a str, &'static str> {
		let length = usize::from(self.u16()?);
		let name = core::str::from_utf8(self.take(length)?).map_err(|_| "invalid name")?;
		if name.is_empty() {
			return Err("empty name");
		}

		Ok(name)
	}

	pub(crate) fn scalar(&mut self) -> Result<ScalarType, &'static str> {
		ScalarType::try_from(self.u8()?)
	}
}
