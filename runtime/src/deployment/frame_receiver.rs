use super::{FrameHeader, FrameProgress, FrameReadError, RECEIVE_WINDOW, RequestFrame};
use alloc::vec::Vec;

/// Incrementally receives at most one host request, without a device command queue.
pub struct FrameReceiver {
	header: [u8; FrameHeader::SIZE],
	header_len: usize,
	parsed: Option<FrameHeader>,
	payload: Vec<u8>,
	payload_len: usize,
}

impl Default for FrameReceiver {
	fn default() -> Self {
		Self {
			header: [0; FrameHeader::SIZE],
			header_len: 0,
			parsed: None,
			payload: Vec::new(),
			payload_len: 0,
		}
	}
}

impl FrameReceiver {
	pub fn has_partial(&self) -> bool {
		self.header_len != 0
	}

	/// Read within the next credit window, leaving any later request in the transport.
	pub fn buffer(&mut self) -> &mut [u8] {
		if self.parsed.is_some() {
			let window_end = (self.payload_len / RECEIVE_WINDOW + 1) * RECEIVE_WINDOW;
			let end = (self.payload_len + 512)
				.min(window_end)
				.min(self.payload.len());
			return &mut self.payload[self.payload_len..end];
		}
		let end = if self.header_len < FrameHeader::MAGIC.len() {
			self.header_len + 1
		} else {
			FrameHeader::SIZE
		};
		&mut self.header[self.header_len..end]
	}

	pub fn received(&mut self, count: usize) -> Result<FrameProgress, FrameReadError> {
		if count == 0 {
			return Ok(FrameProgress::Pending);
		}
		if count > self.buffer().len() {
			return Err(self.fail("invalid received byte count"));
		}
		if self.parsed.is_some() {
			self.payload_len += count;
			if self.payload_len == self.payload.len() {
				return self.finish();
			}

			if self.payload_len.is_multiple_of(RECEIVE_WINDOW) {
				return Ok(FrameProgress::Credit {
					correlation_id: self
						.parsed
						.as_ref()
						.expect("complete header")
						.correlation_id,
					received: self.payload_len as u32,
				});
			}

			return Ok(FrameProgress::Pending);
		}
		if self.header_len < FrameHeader::MAGIC.len() {
			let byte = self.header[self.header_len];
			if byte == FrameHeader::MAGIC[self.header_len] {
				self.header_len += 1;
			} else if byte == FrameHeader::MAGIC[0] {
				self.header[0] = byte;
				self.header_len = 1;
			} else {
				self.header_len = 0;
			}
			return Ok(FrameProgress::Pending);
		}
		self.header_len += count;
		if self.header_len != FrameHeader::SIZE {
			return Ok(FrameProgress::Pending);
		}
		let Some(header) = FrameHeader::decode(&self.header) else {
			return Err(self.fail("invalid frame header"));
		};
		if header.correlation_id == 0 {
			return Err(self.fail("missing request correlation ID"));
		}
		let length = header.length;
		self.parsed = Some(header);
		if self.payload.try_reserve_exact(length).is_err() {
			return Err(self.fail("out of memory"));
		}
		self.payload.resize(length, 0);
		if length == 0 {
			return self.finish();
		}
		Ok(FrameProgress::Pending)
	}

	pub fn expire(&mut self) -> Option<FrameReadError> {
		if !self.has_partial() {
			return None;
		}
		let message = if self.parsed.is_some() {
			"incomplete payload"
		} else {
			"incomplete header"
		};
		Some(self.fail(message))
	}

	fn finish(&mut self) -> Result<FrameProgress, FrameReadError> {
		let header = self.parsed.as_ref().expect("complete header");
		if !header.verify(&self.payload) {
			return Err(self.fail("invalid checksum"));
		}
		let header = self.parsed.take().expect("complete header");
		let payload = core::mem::take(&mut self.payload);
		self.reset();
		Ok(FrameProgress::Frame(RequestFrame { header, payload }))
	}

	fn fail(&mut self, message: &'static str) -> FrameReadError {
		let correlation_id = self
			.parsed
			.as_ref()
			.map_or(0, |header| header.correlation_id);
		self.reset();
		FrameReadError {
			correlation_id,
			message,
		}
	}

	fn reset(&mut self) {
		if self
			.parsed
			.as_ref()
			.is_some_and(|header| header.command == super::WIFI_CONFIGURE)
		{
			self.payload.fill(0);
		}
		self.header_len = 0;
		self.parsed = None;
		self.payload = Vec::new();
		self.payload_len = 0;
	}
}
