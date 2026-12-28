use super::OwnedPayload;
use crate::scheduler::TimerTick;
use alloc::vec::Vec;

#[derive(Debug)]
pub enum RuntimeEvent {
	Timer(TimerTick),
	Inline(Vec<u64>),
	Owned(OwnedPayload),
	NativeJobFault(&'static str),
}
