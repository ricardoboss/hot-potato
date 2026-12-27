use alloc::string::String;

use super::{BASE_MISMATCH, ERROR};

#[derive(Debug)]
pub enum DeploymentError {
	BaseMismatch,
	Other(String),
}

impl DeploymentError {
	pub fn status(&self) -> u8 {
		match self {
			Self::BaseMismatch => BASE_MISMATCH,
			Self::Other(_) => ERROR,
		}
	}

	pub fn message(&self) -> &str {
		match self {
			Self::BaseMismatch => "patch base mismatch",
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
