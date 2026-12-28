use crate::NativeContext;

pub type NativeInvoke =
	fn(Option<&mut NativeContext<'_>>, &[u64], &mut [u64]) -> Result<(), &'static str>;
