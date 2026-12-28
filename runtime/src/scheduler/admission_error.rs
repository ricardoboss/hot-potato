#[derive(Clone, Copy, Debug, Eq, PartialEq)]
pub enum AdmissionError {
	QueueFull,
	JobQueueFull,
	TimerQueueFull,
	MultipleConsumers,
	InvalidReservation,
	OutOfMemory,
}
