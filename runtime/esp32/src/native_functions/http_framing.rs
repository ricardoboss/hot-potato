pub(super) enum Framing {
	Empty,
	Length(usize),
	Chunked,
	Close,
}
