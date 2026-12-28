use core::sync::atomic::{AtomicU32, Ordering};

static NEXT_GENERATION: AtomicU32 = AtomicU32::new(0);

pub(super) fn next_generation() -> u32 {
	let mut current = NEXT_GENERATION.load(Ordering::Relaxed);
	loop {
		let next = current
			.checked_add(1)
			.expect("scheduler generation exhausted");
		match NEXT_GENERATION.compare_exchange_weak(
			current,
			next,
			Ordering::Relaxed,
			Ordering::Relaxed,
		) {
			Ok(_) => return current,
			Err(actual) => current = actual,
		}
	}
}
