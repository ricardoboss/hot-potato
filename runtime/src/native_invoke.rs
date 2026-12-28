use crate::{NativeDirectInvoke, application::NativeJobContext};

#[derive(Clone, Copy, Debug)]
pub enum NativeInvoke {
	Direct(NativeDirectInvoke),
	Job(fn(&mut NativeJobContext<'_>) -> Result<(), &'static str>),
}
