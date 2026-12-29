use alloc::string::String;

#[derive(Debug)]
pub(crate) enum InitializationFailure {
	Application { tag: u16, diagnostic: String },
	Diagnostic(String),
}

impl core::fmt::Display for InitializationFailure {
	fn fmt(&self, formatter: &mut core::fmt::Formatter<'_>) -> core::fmt::Result {
		match self {
			Self::Application { diagnostic, .. } | Self::Diagnostic(diagnostic) => {
				formatter.write_str(diagnostic)
			},
		}
	}
}

impl From<&str> for InitializationFailure {
	fn from(diagnostic: &str) -> Self {
		Self::Diagnostic(diagnostic.into())
	}
}

impl From<String> for InitializationFailure {
	fn from(diagnostic: String) -> Self {
		Self::Diagnostic(diagnostic)
	}
}
