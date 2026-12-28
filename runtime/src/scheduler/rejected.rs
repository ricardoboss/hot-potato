use super::AdmissionError;

#[derive(Debug, Eq, PartialEq)]
pub struct Rejected<T> {
	pub reason: AdmissionError,
	pub payload: T,
}
