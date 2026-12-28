use super::PayloadAccess;

pub enum Delivery<'a, T> {
	Read(&'a T),
	Mutable(&'a mut T),
	Move(T),
}

impl<'a, T> Delivery<'a, T> {
	pub(crate) fn from_payload(payload: &'a mut Option<T>, access: PayloadAccess) -> Self {
		match access {
			PayloadAccess::Read => Self::Read(payload.as_ref().expect("pending payload")),
			PayloadAccess::Mutable => Self::Mutable(payload.as_mut().expect("pending payload")),
			PayloadAccess::Move => Self::Move(payload.take().expect("pending payload")),
		}
	}
}
