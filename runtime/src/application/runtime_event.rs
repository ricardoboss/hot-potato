use crate::scheduler::TimerTick;
use alloc::vec::Vec;

#[derive(Debug)]
pub enum RuntimeEvent {
	Timer(TimerTick),
	Inline(Vec<u64>),
	NativeJob(Result<Vec<u64>, &'static str>),
}
