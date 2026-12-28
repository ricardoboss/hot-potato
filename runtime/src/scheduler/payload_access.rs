#[derive(Clone, Copy, Debug, Eq, PartialEq)]
pub enum PayloadAccess {
	Read,
	Mutable,
	Move,
}
