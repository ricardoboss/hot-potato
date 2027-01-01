use alloc::string::String;

use super::{BASE_MISMATCH, DEPLOYMENT_BUSY, ERROR, RESTART_REQUIRED};

#[derive(Debug)]
pub enum DeploymentError {
	BaseMismatch,
	RestartRequired(String),
	Busy,
	Other(String),
}

impl DeploymentError {
	pub fn status(&self) -> u8 {
		match self {
			Self::BaseMismatch => BASE_MISMATCH,
			Self::RestartRequired(_) => RESTART_REQUIRED,
			Self::Busy => DEPLOYMENT_BUSY,
			Self::Other(_) => ERROR,
		}
	}

	pub fn message(&self) -> &str {
		match self {
			Self::BaseMismatch => "patch base mismatch",
			Self::RestartRequired(message) => message,
			Self::Busy => "native work is running; deployment waits for completion",
			Self::Other(message) => message,
		}
	}
}

impl From<&str> for DeploymentError {
	fn from(message: &str) -> Self {
		Self::Other(message.into())
	}
}

impl From<String> for DeploymentError {
	fn from(message: String) -> Self {
		Self::Other(message)
	}
}
