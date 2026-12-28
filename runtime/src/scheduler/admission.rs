#[derive(Clone, Copy, Debug, Eq, PartialEq)]
pub enum Admission {
	Queued,
	Coalesced,
	NoSubscribers,
}
