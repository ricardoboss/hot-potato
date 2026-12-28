use super::Handler;
use alloc::vec::Vec;

pub(super) fn remap(handlers: &mut Vec<Handler>, map: &mut impl FnMut(Handler) -> Option<usize>) {
	handlers.retain_mut(|handler| {
		if let Some(function) = map(*handler) {
			handler.function = function;
			true
		} else {
			false
		}
	});
}
