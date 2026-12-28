pub(crate) fn leading_zero_count(
	_: Option<&mut crate::NativeContext<'_>>,
	arguments: &[u64],
	results: &mut [u64],
) -> Result<(), &'static str> {
	results[0] = u64::from((arguments[0] as u32).leading_zeros());
	Ok(())
}

use crate::{NativeContext, scheduler::TimerError};

fn write_timer_result(result: Result<u64, TimerError>, words: &mut [u64]) {
	match result {
		Ok(value) => {
			words[0] = 0;
			words[1] = value;
		},
		Err(error) => {
			words[0] = 1;
			words[1] = error as u64;
		},
	}
}

pub(crate) fn timer_create(
	context: Option<&mut NativeContext<'_>>,
	arguments: &[u64],
	results: &mut [u64],
) -> Result<(), &'static str> {
	let context = context.ok_or("timer requires an active component")?;
	write_timer_result(context.create_timer(arguments[0] != 0), results);
	Ok(())
}

pub(crate) fn timer_tick_event(
	_: Option<&mut NativeContext<'_>>,
	arguments: &[u64],
	results: &mut [u64],
) -> Result<(), &'static str> {
	results[0] = arguments[0];
	Ok(())
}

pub(crate) fn timer_start_once(
	context: Option<&mut NativeContext<'_>>,
	arguments: &[u64],
	results: &mut [u64],
) -> Result<(), &'static str> {
	let context = context.ok_or("timer requires an active component")?;
	write_timer_result(
		context
			.arm_timer(arguments[0], arguments[1], false)
			.map(|()| 0),
		results,
	);
	Ok(())
}

pub(crate) fn timer_start_periodic(
	context: Option<&mut NativeContext<'_>>,
	arguments: &[u64],
	results: &mut [u64],
) -> Result<(), &'static str> {
	let context = context.ok_or("timer requires an active component")?;
	write_timer_result(
		context
			.arm_timer(arguments[0], arguments[1], true)
			.map(|()| 0),
		results,
	);
	Ok(())
}

pub(crate) fn timer_cancel(
	context: Option<&mut NativeContext<'_>>,
	arguments: &[u64],
	results: &mut [u64],
) -> Result<(), &'static str> {
	let context = context.ok_or("timer requires an active component")?;
	write_timer_result(context.cancel_timer(arguments[0]).map(|()| 0), results);
	Ok(())
}

pub(crate) fn timer_subscribe(
	context: Option<&mut NativeContext<'_>>,
	arguments: &[u64],
	results: &mut [u64],
) -> Result<(), &'static str> {
	let context = context.ok_or("event requires an active component")?;
	write_timer_result(
		context
			.subscribe_timer(
				arguments[0],
				(arguments[1] - 1) as usize,
				arguments[2] as i32,
			)
			.map(|()| 0),
		results,
	);
	Ok(())
}

pub(crate) fn timer_unsubscribe(
	context: Option<&mut NativeContext<'_>>,
	arguments: &[u64],
	results: &mut [u64],
) -> Result<(), &'static str> {
	let context = context.ok_or("event requires an active component")?;
	write_timer_result(
		context
			.unsubscribe_timer(arguments[0], (arguments[1] - 1) as usize)
			.map(|()| 0),
		results,
	);
	Ok(())
}

pub(crate) fn timer_tick_timer(
	context: Option<&mut NativeContext<'_>>,
	arguments: &[u64],
	results: &mut [u64],
) -> Result<(), &'static str> {
	results[0] = context
		.ok_or("timer requires an active event")?
		.tick_timer(arguments[0])?;
	Ok(())
}

pub(crate) fn request_rebuild(
	context: Option<&mut NativeContext<'_>>,
	_: &[u64],
	_: &mut [u64],
) -> Result<(), &'static str> {
	context
		.ok_or("rebuild requires an active component")?
		.request_rebuild()
}
