#[derive(Clone, Copy, Debug, Eq, PartialEq)]
pub enum EventResourceError {
	SourceLimit,
	SubscriptionLimit,
	MultipleConsumers,
	OutOfMemory,
}
