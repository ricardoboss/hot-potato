use anyhow::{Context, Result, bail, ensure};
use esp_idf_part::PartitionTable;
use espflash::connection::{Connection, ResetAfterOperation, ResetBeforeOperation};
use espflash::flasher::{FlashSize, Flasher};
use espflash::image_format::Segment;
use espflash::target::Chip;
use serialport::{FlowControl, SerialPortType};
use std::fs;
use std::path::Path;

use crate::progress::Progress;
use crate::warnings::WARNINGS;

const BOOTLOADER_OFFSET: u32 = 0x1000;
const PARTITION_OFFSET: u32 = 0x8000;
const APP_OFFSET: u32 = 0x10000;
const PARTITION_SECTOR: u32 = 0x1000;
const FLASH_SIZE: u32 = FlashSize::_4Mb.size();

struct Firmware {
	bootloader: Vec<u8>,
	partitions: Vec<u8>,
	app: Vec<u8>,
}

impl Firmware {
	fn read(directory: &Path) -> Result<Self> {
		let read =
			|name| fs::read(directory.join(name)).with_context(|| format!("Could not read {name}"));
		let firmware = Self {
			bootloader: read("bootloader.bin")?,
			partitions: read("partition-table.bin")?,
			app: read("hotpotato-esp32.bin")?,
		};
		firmware.validate()?;

		Ok(firmware)
	}

	fn validate(&self) -> Result<()> {
		validate_image("Bootloader", &self.bootloader)?;
		validate_image("Runtime", &self.app)?;
		ensure!(
			self.bootloader.len() <= (PARTITION_OFFSET - BOOTLOADER_OFFSET) as usize,
			"Bootloader overlaps partition table"
		);
		let app_size = validate_partitions(&self.partitions)?;
		ensure!(
			self.app.len() <= app_size as usize,
			"Runtime image exceeds its factory application partition"
		);

		Ok(())
	}

	fn segments(&self) -> [Segment<'_>; 3] {
		[
			Segment::new(BOOTLOADER_OFFSET, &self.bootloader),
			Segment::new(PARTITION_OFFSET, &self.partitions),
			Segment::new(APP_OFFSET, &self.app),
		]
	}
}

fn validate_image(name: &str, data: &[u8]) -> Result<()> {
	ensure!(
		data.len() >= 24 && data[0] == 0xe9,
		"{name} is not an ESP image"
	);
	ensure!(
		data[12..14] == [0, 0],
		"{name} is not a classic ESP32 image"
	);
	ensure!(
		data[3] >> 4 == 2,
		"{name} is not configured for 4 MiB flash"
	);

	Ok(())
}

fn validate_partitions(data: &[u8]) -> Result<u32> {
	ensure!(
		!data.is_empty()
			&& data.len().is_multiple_of(32)
			&& data.len() <= PARTITION_SECTOR as usize,
		"Invalid partition table size"
	);
	let mut app_size = None;
	let mut ranges = Vec::<(u32, u32)>::new();

	for entry in data.as_chunks::<32>().0 {
		match &entry[..2] {
			[0xff, 0xff] | [0xeb, 0xeb] => break,
			[0xaa, 0x50] => {},
			_ => bail!("Invalid partition table entry"),
		}

		let offset = u32::from_le_bytes(entry[4..8].try_into()?);
		let size = u32::from_le_bytes(entry[8..12].try_into()?);
		let end = offset
			.checked_add(size)
			.context("Partition address overflows")?;
		ensure!(
			offset >= PARTITION_OFFSET + PARTITION_SECTOR
				&& offset.is_multiple_of(PARTITION_SECTOR)
				&& size != 0 && size.is_multiple_of(PARTITION_SECTOR)
				&& end <= FLASH_SIZE,
			"Partition falls outside the 4 MiB flash layout"
		);
		ensure!(
			ranges
				.iter()
				.all(|&(start, stop)| end <= start || offset >= stop),
			"Partition table contains overlapping partitions"
		);
		ranges.push((offset, end));

		if entry[2..4] == [0, 0] {
			ensure!(
				offset == APP_OFFSET && app_size.is_none(),
				"Invalid factory application partition"
			);
			app_size = Some(size);
		}
	}

	let parsed = PartitionTable::try_from_bytes(data).context("Invalid ESP-IDF partition table")?;
	ensure!(
		parsed == target_partition_table()?,
		"Partition table does not match the supported layout"
	);

	app_size.context("No factory application partition at 0x10000")
}

fn target_partition_table() -> Result<PartitionTable> {
	PartitionTable::try_from_str(include_str!("../../esp32/partitions.csv"))
		.context("Invalid bundled ESP32 partition layout")
}

pub(crate) fn write_partition_table(path: &Path) -> Result<()> {
	let bytes = target_partition_table()?
		.to_bin()
		.context("Could not encode partition table")?;
	validate_partitions(&bytes)?;
	fs::write(path, bytes).context("Could not write partition table")
}

pub(crate) fn validate_bundle(directory: &Path) -> Result<()> {
	Firmware::read(directory)?;

	Ok(())
}

pub(crate) fn flash(port: &str, directory: &Path) -> Result<()> {
	let firmware = Firmware::read(directory)?;
	WARNINGS.install()?;
	let port_info = serialport::available_ports()
		.context("Could not enumerate serial ports")?
		.into_iter()
		.find(|candidate| candidate.port_name.eq_ignore_ascii_case(port))
		.with_context(|| format!("Serial port {port} is not present"))?;
	let SerialPortType::UsbPort(info) = port_info.port_type else {
		bail!("Serial port {port} is not a USB serial device");
	};

	eprintln!("Connecting to {}...", port_info.port_name);
	let serial = serialport::new(port_info.port_name, 115_200)
		.flow_control(FlowControl::None)
		.open_native()
		.context("Could not open the selected serial port")?;
	let connection = Connection::new(
		serial,
		info,
		ResetAfterOperation::HardReset,
		ResetBeforeOperation::DefaultReset,
		115_200,
	);
	let mut flasher = Flasher::connect(connection, true, true, false, Some(Chip::Esp32), None)
		.context("Could not connect to a classic ESP32")?;
	ensure!(
		flasher.chip() == Chip::Esp32,
		"Only classic ESP32 targets are supported"
	);
	ensure!(
		!flasher.secure_download_mode(),
		"Secure download mode is not supported"
	);
	let device = flasher
		.device_info()
		.context("Could not read target information")?;
	ensure!(
		device.flash_size.size() >= FLASH_SIZE,
		"Target flash is smaller than the 4 MiB firmware layout"
	);
	ensure!(
		!WARNINGS.occurred(),
		"Target detection reported warnings; refusing to write flash"
	);
	eprintln!(
		"Detected {} with {} MB flash.",
		device.chip,
		device.flash_size.size() / (1024 * 1024)
	);
	flasher
		.write_bins_to_flash(&firmware.segments(), &mut Progress::default())
		.context("Firmware flashing failed")?;

	eprintln!("Runtime installed and device restarted.");

	Ok(())
}

#[cfg(test)]
mod tests {
	use super::*;

	fn image() -> Vec<u8> {
		let mut bytes = vec![0; 24];
		bytes[0] = 0xe9;
		bytes[3] = 0x20;

		bytes
	}

	fn partition(offset: u32, size: u32) -> Vec<u8> {
		let mut bytes = vec![0; 32];
		bytes[..2].copy_from_slice(&[0xaa, 0x50]);
		bytes[4..8].copy_from_slice(&offset.to_le_bytes());
		bytes[8..12].copy_from_slice(&size.to_le_bytes());
		bytes[12..19].copy_from_slice(b"factory");
		bytes.extend([0xff; 32]);

		bytes
	}

	fn firmware() -> Firmware {
		Firmware {
			bootloader: image(),
			partitions: target_partition_table().unwrap().to_bin().unwrap(),
			app: image(),
		}
	}

	#[test]
	fn accepts_classic_esp32_layout() {
		assert!(firmware().validate().is_ok());
	}

	#[test]
	fn target_layout_preserves_system_and_reserves_application_space() {
		let table = target_partition_table().unwrap();
		let encoded = table.to_bin().unwrap();
		assert_eq!(validate_partitions(&encoded).unwrap(), 0x180000);
		let nvs = table.find("nvs").unwrap();
		let phy = table.find("phy_init").unwrap();
		let apps = table.find("hp_apps").unwrap();
		assert_eq!((nvs.offset(), nvs.size()), (0x9000, 0x6000));
		assert_eq!((phy.offset(), phy.size()), (0xf000, 0x1000));
		assert_eq!((apps.offset(), apps.size()), (0x190000, 0x270000));
		assert_eq!(apps.offset() + apps.size(), FLASH_SIZE);
	}

	#[test]
	fn rejects_wrong_chip_and_flash_header() {
		let mut fixture = firmware();
		fixture.app[12] = 5;
		assert!(fixture.validate().is_err());
		fixture.app[12] = 0;
		fixture.app[3] = 0x10;
		assert!(fixture.validate().is_err());
	}

	#[test]
	fn rejects_segment_overlap_and_overflow() {
		let mut fixture = firmware();
		fixture
			.bootloader
			.resize((PARTITION_OFFSET - BOOTLOADER_OFFSET + 1) as usize, 0);
		assert!(fixture.validate().is_err());
		let mut fixture = firmware();
		fixture.app.resize(0x180000 + 1, 0);
		assert!(fixture.validate().is_err());
		assert!(validate_partitions(&partition(APP_OFFSET + 0x1000, PARTITION_SECTOR)).is_err());
		assert!(validate_partitions(&partition(APP_OFFSET, u32::MAX)).is_err());
	}
}
