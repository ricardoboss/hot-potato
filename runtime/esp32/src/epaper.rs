use esp_idf_hal::{
	gpio::{Gpio4, Gpio5, Gpio12, Gpio16, Gpio17, Gpio18, Gpio23, Gpio39, Input, PinDriver, Pull},
	spi::SPI3,
};
use std::sync::Mutex;

pub(crate) mod error;
pub(crate) mod history;
mod panel;
mod partial_waveform;
pub(crate) mod raster;
pub(crate) mod refresh_kind;

use error::DisplayError;
use history::History;
use panel::Panel;
use refresh_kind::RefreshKind;

static PANEL: Mutex<Option<Panel>> = Mutex::new(None);
static HISTORY: Mutex<History> = Mutex::new(History::new());
static BUTTON: Mutex<Option<PinDriver<'static, Input>>> = Mutex::new(None);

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

pub(crate) fn present(frame: &[u8], force_full: bool) -> Result<RefreshKind, DisplayError> {
	let mut panel = PANEL.lock().map_err(|_| DisplayError::Unavailable)?;
	let panel = panel.as_mut().ok_or(DisplayError::Unavailable)?;
	let mut history = HISTORY.lock().map_err(|_| DisplayError::Unavailable)?;
	history.present(frame, force_full, |frame, previous| {
		panel.refresh(frame, previous)
	})
}

pub(crate) fn button_pressed() -> bool {
	BUTTON
		.try_lock()
		.ok()
		.is_some_and(|button| button.as_ref().is_some_and(PinDriver::is_low))
}
