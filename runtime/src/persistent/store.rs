use alloc::vec::Vec;
use sha2::{Digest, Sha256};

use super::{AppFlash, slot::Slot};
use crate::deployment::MAX_PAYLOAD;

const SLOT_COUNT: usize = 2;
const WRITE_ALIGNMENT: usize = 4;
const VERIFY_CHUNK: usize = 512;

/// One logical installed app, with two independently erasable storage slots.
pub struct PersistentStore<F> {
	flash: F,
	slot_size: usize,
	erase_size: usize,
	pending: Option<Slot>,
}

impl<F: AppFlash> PersistentStore<F> {
	pub fn new(flash: F) -> Result<Self, &'static str> {
		let erase_size = flash.erase_size();
		if erase_size < Slot::HEADER_LENGTH || !erase_size.is_multiple_of(WRITE_ALIGNMENT) {
			return Err("invalid app partition erase size");
		}

		let slot_size = (flash.capacity() / SLOT_COUNT / erase_size) * erase_size;
		if slot_size < erase_size + MAX_PAYLOAD.div_ceil(erase_size) * erase_size {
			return Err("app partition is too small");
		}

		Ok(Self {
			flash,
			slot_size,
			erase_size,
			pending: None,
		})
	}

	/// Returns the most recent complete, integrity-checked installed image.
	pub fn load(&mut self) -> Result<Option<Vec<u8>>, &'static str> {
		let latest = self.latest()?;
		self.load_slot(latest)
	}

	pub fn load_previous(&mut self) -> Result<Option<Vec<u8>>, &'static str> {
		let Some(latest) = self.latest()? else {
			return Ok(None);
		};
		let candidate = self.read_slot(1 - latest.index)?;
		let previous = if let Some(slot) = candidate
			&& slot.generation < latest.generation
			&& self.verify(slot)?
		{
			Some(slot)
		} else {
			None
		};
		self.load_slot(previous)
	}

	fn load_slot(&mut self, slot: Option<Slot>) -> Result<Option<Vec<u8>>, &'static str> {
		let Some(slot) = slot else {
			return Ok(None);
		};
		let mut image = Vec::new();
		image
			.try_reserve_exact(slot.length)
			.map_err(|_| "out of memory")?;
		image.resize(slot.length, 0);
		self.flash
			.read(self.payload_offset(slot.index), &mut image)?;
		if <[u8; 32]>::from(Sha256::digest(&image)) != slot.digest {
			return Err("installed image changed during read");
		}

		Ok(Some(image))
	}

	pub fn fingerprint(&mut self) -> Result<Option<[u8; 32]>, &'static str> {
		Ok(self.latest()?.map(|slot| slot.digest))
	}

	/// Write and verify the inactive slot without publishing its header. The old slot is untouched.
	pub fn stage(&mut self, image: &[u8]) -> Result<(), &'static str> {
		self.pending = None;
		if image.is_empty() || image.len() > MAX_PAYLOAD {
			return Err("invalid persistent image size");
		}

		let latest = self.latest()?;
		let digest: [u8; 32] = Sha256::digest(image).into();
		if let Some(current) = latest
			&& current.digest == digest
		{
			return Ok(());
		}

		let generation = latest
			.map_or(Some(1), |slot| slot.generation.checked_add(1))
			.ok_or("persistent generation exhausted")?;
		let index = latest.map_or(0, |slot| 1 - slot.index);
		let slot = Slot {
			index,
			generation,
			length: image.len(),
			digest,
		};
		let erase_length =
			self.erase_size + image.len().div_ceil(self.erase_size) * self.erase_size;
		self.flash.erase(index * self.slot_size, erase_length)?;
		let offset = self.payload_offset(index);
		let (chunks, tail) = image.as_chunks::<WRITE_ALIGNMENT>();
		let aligned = chunks.as_flattened();
		if !aligned.is_empty() {
			self.flash.write(offset, aligned)?;
		}
		if !tail.is_empty() {
			let mut padded = [0xff; WRITE_ALIGNMENT];
			padded[..tail.len()].copy_from_slice(tail);
			self.flash.write(offset + aligned.len(), &padded)?;
		}
		if !self.verify(slot)? {
			return Err("persistent image verification failed");
		}

		self.pending = Some(slot);
		Ok(())
	}

	/// Publish the verified image. A torn header fails its checksum and cannot become active.
	pub fn commit(&mut self) -> Result<(), &'static str> {
		let Some(slot) = self.pending.take() else {
			return Ok(());
		};
		let bytes = slot.encode();
		self.flash.write(slot.index * self.slot_size, &bytes)?;
		if self.read_slot(slot.index)? != Some(slot) {
			return Err("persistent commit verification failed");
		}

		Ok(())
	}

	fn payload_offset(&self, index: usize) -> usize {
		index * self.slot_size + self.erase_size
	}

	fn read_slot(&mut self, index: usize) -> Result<Option<Slot>, &'static str> {
		let mut bytes = [0; Slot::HEADER_LENGTH];
		self.flash.read(index * self.slot_size, &mut bytes)?;
		Ok(Slot::decode(index, &bytes, MAX_PAYLOAD))
	}

	fn verify(&mut self, slot: Slot) -> Result<bool, &'static str> {
		let mut hash = Sha256::new();
		let mut buffer = [0; VERIFY_CHUNK];
		let mut offset = 0;
		let base = self.payload_offset(slot.index);
		while offset < slot.length {
			let count = (slot.length - offset).min(buffer.len());
			self.flash.read(base + offset, &mut buffer[..count])?;
			hash.update(&buffer[..count]);
			offset += count;
		}

		Ok(<[u8; 32]>::from(hash.finalize()) == slot.digest)
	}

	fn latest(&mut self) -> Result<Option<Slot>, &'static str> {
		let mut latest: Option<Slot> = None;
		for index in 0..SLOT_COUNT {
			if let Some(slot) = self.read_slot(index)?
				&& latest.is_none_or(|current| slot.generation > current.generation)
				&& self.verify(slot)?
			{
				latest = Some(slot);
			}
		}

		Ok(latest)
	}
}
