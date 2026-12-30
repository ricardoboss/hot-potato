#[repr(u8)]
#[derive(Clone, Copy, Debug, Eq, PartialEq)]
pub(crate) enum RefreshKind {
	Unchanged,
	Full,
	Partial,
}
