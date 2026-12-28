use crate::NativeContext;

pub type NativeDirectInvoke =
	fn(Option<&mut NativeContext<'_>>, &[u64], &mut [u64]) -> Result<(), &'static str>;
