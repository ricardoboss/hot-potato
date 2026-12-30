#[repr(u8)]
#[derive(Clone, Copy, Debug, Eq, PartialEq)]
pub enum NativeValueAccess {
	Inline,
	Move,
	Read,
	Mutable,
}
