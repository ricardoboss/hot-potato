use crate::scheduler::TimerTick;
use alloc::vec::Vec;

#[derive(Debug)]
pub enum RuntimeEvent {
	Timer(TimerTick),
	NativeJob(Result<Vec<u64>, &'static str>),
}
