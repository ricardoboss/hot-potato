use crate::{
	NativeDirectInvoke, NativeValueAccess, NativeValueContext, application::NativeJobContext,
};

#[derive(Clone, Copy, Debug)]
pub enum NativeInvoke {
	Direct(NativeDirectInvoke),
	Value(
		fn(&mut NativeValueContext<'_>) -> Result<(), &'static str>,
		&'static [NativeValueAccess],
	),
	Job(fn(&mut NativeJobContext<'_>) -> Result<(), &'static str>),
}
