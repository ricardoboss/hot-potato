#[derive(Clone, Copy, Debug, Eq, PartialEq)]
pub enum EventResourceError {
	SourceLimit,
	InvalidBinding,
	InvalidHandle,
	SubscriptionLimit,
	MultipleConsumers,
	OutOfMemory,
}

impl EventResourceError {
	pub fn message(self) -> &'static str {
		match self {
			Self::SourceLimit => "event source limit exceeded",
			Self::SubscriptionLimit => "event subscription limit exceeded",
			Self::MultipleConsumers => "event has multiple moving consumers",
			Self::InvalidBinding => "invalid event binding",
			Self::InvalidHandle => "invalid event source",
			Self::OutOfMemory => "out of memory",
		}
	}
}
