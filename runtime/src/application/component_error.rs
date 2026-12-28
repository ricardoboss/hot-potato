use super::ComponentDescription;

#[derive(Debug)]
pub enum ComponentError<T, K, C, E, F> {
	Initialization(ComponentDescription<T, K, C>, E),
	Fault(F),
	DuplicateKey,
	LimitExceeded,
	OutOfMemory,
}
