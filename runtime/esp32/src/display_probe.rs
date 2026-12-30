use esp_idf_hal::{
	gpio::{Gpio4, Gpio5, Gpio12, Gpio16, Gpio17, Gpio18, Gpio23, Gpio39, Input, PinDriver, Pull},
	spi::SPI3,
};
use hotpotato_vm::{NativeBinding, NativeContext, NativeInvoke, ScalarType};
use std::{
	sync::{
		Mutex,
		atomic::{AtomicU32, Ordering},
	},
	time::Instant,
};

#[cfg(not(feature = "display-probe-library"))]
mod custom;
mod error;
#[cfg(feature = "display-probe-library")]
mod library;
mod panel;
mod pattern;
use error::Error;
use panel::Panel;

static PANEL: Mutex<Option<Panel>> = Mutex::new(None);
static BUTTON: Mutex<Option<PinDriver<'static, Input>>> = Mutex::new(None);
static PHASE: AtomicU32 = AtomicU32::new(0);
static ELAPSED: AtomicU32 = AtomicU32::new(0);
static MODE: AtomicU32 = AtomicU32::new(0);
pub(super) const BUSY_TIMEOUT_MS: u32 = 12_000;

pub(super) fn mode(partial: bool) {
	MODE.store(u32::from(partial), Ordering::Release);
}

pub(super) fn stage(phase: u32) {
	PHASE.store(phase, Ordering::Release);
}

pub(crate) fn initialize(
	spi: SPI3<'static>,
	pins: (
		Gpio18<'static>,
		Gpio23<'static>,
		Gpio5<'static>,
		Gpio17<'static>,
		Gpio16<'static>,
		Gpio4<'static>,
		Gpio12<'static>,
		Gpio39<'static>,
	),
) {
	let (clock, mosi, select, dc, reset, busy, power, button) = pins;
	*PANEL.lock().expect("display mutex") =
		Panel::new(spi, (clock, mosi, select, dc, reset, busy, power)).ok();
	*BUTTON.lock().expect("button mutex") = PinDriver::input(button, Pull::Floating).ok();
}

fn show(
	_: Option<&mut NativeContext<'_>>,
	arguments: &[u64],
	results: &mut [u64],
) -> Result<(), &'static str> {
	let result: Result<u32, Error> = (|| {
		let mut frame = pattern::frame(arguments[0] as u8)?;
		let mut panel = PANEL.lock().map_err(|_| Error::Unavailable)?;
		let panel = panel.as_mut().ok_or(Error::Unavailable)?;
		let start = Instant::now();
		let result = panel.show(arguments[0] as u8, &mut frame);
		let elapsed = start.elapsed().as_millis() as u32;
		ELAPSED.store(elapsed, Ordering::Release);
		result?;

		Ok(elapsed)
	})();
	match result {
		Ok(milliseconds) => {
			results[0] = 0;
			results[1] = milliseconds.into();
		},
		Err(error) => {
			results[0] = 1;
			results[1] = error as u64;
		},
	}

	Ok(())
}

fn pressed(
	_: Option<&mut NativeContext<'_>>,
	_: &[u64],
	results: &mut [u64],
) -> Result<(), &'static str> {
	let button = BUTTON.try_lock().map_err(|_| "button unavailable")?;
	results[0] = u64::from(button.as_ref().is_some_and(PinDriver::is_low));

	Ok(())
}

fn phase(
	_: Option<&mut NativeContext<'_>>,
	_: &[u64],
	results: &mut [u64],
) -> Result<(), &'static str> {
	results[0] = PHASE.load(Ordering::Acquire).into();
	Ok(())
}

fn elapsed(
	_: Option<&mut NativeContext<'_>>,
	_: &[u64],
	results: &mut [u64],
) -> Result<(), &'static str> {
	results[0] = ELAPSED.load(Ordering::Acquire).into();
	Ok(())
}

fn last_mode(
	_: Option<&mut NativeContext<'_>>,
	_: &[u64],
	results: &mut [u64],
) -> Result<(), &'static str> {
	results[0] = MODE.load(Ordering::Acquire).into();
	Ok(())
}
const MODE_BINDING: NativeBinding = NativeBinding {
	name: "Test.DisplayProbe.Mode",
	parameters: &[],
	return_layout: &[ScalarType::U32],
	contextual: false,
	effects: 14,
	invoke: NativeInvoke::Direct(last_mode),
};

const PHASE_BINDING: NativeBinding = NativeBinding {
	name: "Test.DisplayProbe.Phase",
	parameters: &[],
	return_layout: &[ScalarType::U32],
	contextual: false,
	effects: 14,
	invoke: NativeInvoke::Direct(phase),
};
const ELAPSED_BINDING: NativeBinding = NativeBinding {
	name: "Test.DisplayProbe.Elapsed",
	parameters: &[],
	return_layout: &[ScalarType::U32],
	contextual: false,
	effects: 14,
	invoke: NativeInvoke::Direct(elapsed),
};

const SHOW: NativeBinding = NativeBinding {
	name: "Test.DisplayProbe.Show",
	parameters: &[ScalarType::U8],
	return_layout: &[ScalarType::U8, ScalarType::U32],
	contextual: false,
	effects: 0,
	invoke: NativeInvoke::Direct(show),
};

const BUTTON_PRESSED: NativeBinding = NativeBinding {
	name: "Test.DisplayProbe.ButtonPressed",
	parameters: &[],
	return_layout: &[ScalarType::Bool],
	contextual: false,
	effects: 14,
	invoke: NativeInvoke::Direct(pressed),
};

pub(crate) fn bindings() -> &'static [NativeBinding] {
	const N: usize = crate::generated_bindings::BINDINGS.len();
	static BINDINGS: [NativeBinding; N + 5] = {
		let mut result = [BUTTON_PRESSED; N + 5];
		let mut i = 0;
		while i < N {
			result[i] = crate::generated_bindings::BINDINGS[i];
			i += 1;
		}
		result[N] = SHOW;
		result[N + 1] = PHASE_BINDING;
		result[N + 2] = ELAPSED_BINDING;
		result[N + 3] = MODE_BINDING;
		result
	};
	&BINDINGS
}
