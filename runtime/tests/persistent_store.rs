mod common;

use std::{cell::RefCell, rc::Rc};

use hotpotato_vm::persistent::{AppFlash, PersistentStore};

const SECTOR: usize = 4096;
const CAPACITY: usize = 80 * 1024;

#[derive(Clone)]
struct Flash(Rc<RefCell<FlashState>>);

struct FlashState {
	bytes: Vec<u8>,
	remaining: Option<usize>,
	writes: usize,
}

impl Flash {
	fn new() -> Self {
		Self(Rc::new(RefCell::new(FlashState {
			bytes: vec![0xff; CAPACITY],
			remaining: None,
			writes: 0,
		})))
	}

	fn power_cut_after(&self, bytes: Option<usize>) {
		self.0.borrow_mut().remaining = bytes;
	}
}

impl AppFlash for Flash {
	fn capacity(&self) -> usize {
		CAPACITY
	}
	fn erase_size(&self) -> usize {
		SECTOR
	}

	fn read(&mut self, offset: usize, bytes: &mut [u8]) -> Result<(), &'static str> {
		bytes.copy_from_slice(&self.0.borrow().bytes[offset..offset + bytes.len()]);
		Ok(())
	}

	fn erase(&mut self, offset: usize, length: usize) -> Result<(), &'static str> {
		assert_eq!(offset % SECTOR, 0);
		assert_eq!(length % SECTOR, 0);
		let mut state = self.0.borrow_mut();
		state.writes += 1;
		for index in offset..offset + length {
			state.consume()?;
			state.bytes[index] = 0xff;
		}
		Ok(())
	}

	fn write(&mut self, offset: usize, bytes: &[u8]) -> Result<(), &'static str> {
		assert_eq!(offset % 4, 0);
		assert_eq!(bytes.len() % 4, 0);
		let mut state = self.0.borrow_mut();
		state.writes += 1;
		for (index, &byte) in bytes.iter().enumerate() {
			state.consume()?;
			let old = &mut state.bytes[offset + index];
			assert_eq!(*old & byte, byte);
			*old &= byte;
		}
		Ok(())
	}
}

impl FlashState {
	fn consume(&mut self) -> Result<(), &'static str> {
		if let Some(remaining) = self.remaining.as_mut() {
			if *remaining == 0 {
				return Err("power loss");
			}
			*remaining -= 1;
		}
		Ok(())
	}
}

#[test]
fn uncommitted_image_does_not_replace_previous_boot_image() {
	let flash = Flash::new();
	let mut store = PersistentStore::new(flash.clone()).unwrap();
	assert_eq!(store.load().unwrap(), None);
	store.stage(b"first").unwrap();
	assert_eq!(store.load().unwrap(), None);
	store.commit().unwrap();
	store.stage(b"second").unwrap();
	assert_eq!(
		PersistentStore::new(flash.clone()).unwrap().load().unwrap(),
		Some(b"first".to_vec())
	);
	store.commit().unwrap();
	assert_eq!(
		PersistentStore::new(flash).unwrap().load().unwrap(),
		Some(b"second".to_vec())
	);
}

#[test]
fn interrupted_erase_write_or_header_preserves_previous_generation() {
	let image = vec![0x42; 1025];
	let mut cut_points = vec![0, 1, SECTOR, 2 * SECTOR - 1, 2 * SECTOR, 2 * SECTOR + 513];
	// The staged image uses two sectors and a padded 1028-byte payload. Interrupt every byte of the header.
	cut_points.extend((0..84).map(|i| 2 * SECTOR + 1028 + i));
	for cut in cut_points {
		let flash = Flash::new();
		let mut store = PersistentStore::new(flash.clone()).unwrap();
		store.stage(b"previous").unwrap();
		store.commit().unwrap();
		flash.power_cut_after(Some(cut));
		assert!(store.stage(&image).and_then(|_| store.commit()).is_err());
		flash.power_cut_after(None);
		assert_eq!(
			PersistentStore::new(flash).unwrap().load().unwrap(),
			Some(b"previous".to_vec()),
			"cut at {cut}"
		);
	}
}

#[test]
fn corrupt_newest_image_falls_back_and_identical_install_does_not_erase() {
	let flash = Flash::new();
	let mut store = PersistentStore::new(flash.clone()).unwrap();
	store.stage(b"first").unwrap();
	store.commit().unwrap();
	store.stage(b"second").unwrap();
	store.commit().unwrap();
	let writes = flash.0.borrow().writes;
	store.stage(b"second").unwrap();
	store.commit().unwrap();
	assert_eq!(flash.0.borrow().writes, writes);
	flash.0.borrow_mut().bytes[CAPACITY / 2 + SECTOR] ^= 1;
	assert_eq!(store.load().unwrap(), Some(b"first".to_vec()));
}

#[test]
fn installation_activates_and_boots_committed_image_without_persisting_ram_uploads() {
	use hotpotato_vm::deployment::{Deployment, INVOKE, UPLOAD};
	let flash = Flash::new();
	let mut store = PersistentStore::new(flash.clone()).unwrap();
	let mut device = Deployment::default();
	let first = common::application(&[("Answer", &common::answer(42))]);
	let second = common::application(&[("Answer", &common::answer(43))]);
	let hash = device.install_at(&mut store, first.clone(), 0).unwrap();
	assert_eq!(device.active_fingerprint().unwrap().as_slice(), hash);
	assert_eq!(device.handle(INVOKE, b"Answer".to_vec()).unwrap(), b"42");
	let writes = flash.0.borrow().writes;
	assert!(
		device
			.install_at(&mut store, b"bad image".to_vec(), 0)
			.is_err()
	);
	assert_eq!(flash.0.borrow().writes, writes);
	assert_eq!(device.handle(INVOKE, b"Answer".to_vec()).unwrap(), b"42");
	device.handle(UPLOAD, second.clone()).unwrap();
	assert_eq!(device.handle(INVOKE, b"Answer".to_vec()).unwrap(), b"43");
	assert_eq!(store.load().unwrap(), Some(first.clone()));
	let mut reboot = Deployment::default();
	reboot
		.handle(UPLOAD, store.load().unwrap().unwrap())
		.unwrap();
	assert_eq!(reboot.handle(INVOKE, b"Answer".to_vec()).unwrap(), b"42");
	assert_eq!(store.load_previous().unwrap(), None);
	device.install_at(&mut store, second.clone(), 0).unwrap();
	assert_eq!(store.load().unwrap(), Some(second));
	assert_eq!(store.load_previous().unwrap(), Some(first));
}
