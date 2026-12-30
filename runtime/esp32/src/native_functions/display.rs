use crate::epaper::{self, error::DisplayError};
use hotpotato_vm::{NativeContext, application::NativeJobContext, memory::PackedList};
use std::time::Instant;

pub(crate) fn display_present(context: &mut NativeJobContext<'_>) -> Result<(), &'static str> {
	let canvas = context.take_list(0)?.ok_or("missing canvas")?;
	let force_full = context.argument_word(1)? == 1;
	let start = Instant::now();
	let result = PackedList::detached_u8(&canvas)
		.map_err(|_| DisplayError::InvalidCanvas)
		.and_then(|frame| epaper::present(frame, force_full));
	// Keep the owned allocation in the completion independent of the display outcome.
	match result {
		Ok(kind) => {
			context.set_result_word(0, 0)?;
			context.set_result_word(2, kind as u64)?;
			context.set_result_word(1, start.elapsed().as_millis().min(u32::MAX as u128) as u64)?;
		},
		Err(error) => {
			context.set_result_word(0, 1)?;
			context.set_result_word(1, error as u64)?;
		},
	}

	context.set_result_list(3, canvas)
}

pub(crate) fn display_button_pressed(
	_: Option<&mut NativeContext<'_>>,
	_: &[u64],
	results: &mut [u64],
) -> Result<(), &'static str> {
	results[0] = u64::from(epaper::button_pressed());
	Ok(())
}
