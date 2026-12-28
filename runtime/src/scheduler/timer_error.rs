use super::AdmissionError;

#[repr(u8)]
#[derive(Clone, Copy, Debug, Eq, PartialEq)]
pub enum TimerError {
	InvalidHandle,
	Armed,
	InvalidDuration,
	QueueFull,
	TimerLimit,
	OutOfMemory,
	SubscriptionLimit,
	DuplicateSubscription,
	MissingSubscription,
}

impl From<AdmissionError> for TimerError {
	fn from(error: AdmissionError) -> Self {
		match error {
			AdmissionError::QueueFull => Self::QueueFull,
			AdmissionError::TimerQueueFull | AdmissionError::JobQueueFull => Self::TimerLimit,
			AdmissionError::OutOfMemory => Self::OutOfMemory,
			AdmissionError::InvalidReservation | AdmissionError::MultipleConsumers => {
				Self::InvalidHandle
			},
		}
	}
}
