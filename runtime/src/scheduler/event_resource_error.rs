#[derive(Clone, Copy, Debug, Eq, PartialEq)]
pub enum EventResourceError {
	SourceLimit,
	InvalidBinding,
	InvalidHandle,
	SubscriptionLimit,
	MultipleConsumers,
	OutOfMemory,
}
