use crate::{NativeInvoke, NativeValueAccess, ScalarType, ValueLayout};

#[derive(Clone, Copy, Debug)]
pub struct NativeBinding {
	pub name: &'static str,
	pub parameters: &'static [ScalarType],
	pub return_layout: &'static [ScalarType],
	pub contextual: bool,
	pub effects: u8,
	pub invoke: NativeInvoke,
}

impl NativeBinding {
	pub const MAY_BLOCK: u8 = 1 << 3;

	pub fn may_block(&self) -> bool {
		self.effects & Self::MAY_BLOCK != 0
	}

	pub fn job_only(&self) -> bool {
		matches!(self.invoke, NativeInvoke::Job(_))
	}

	pub(crate) fn value_access(&self) -> Option<&'static [NativeValueAccess]> {
		match self.invoke {
			NativeInvoke::Value(_, access) => Some(access),
			_ => None,
		}
	}

	pub(crate) fn matches(
		&self,
		name: &str,
		parameters: &[u8],
		return_layout: ValueLayout<'_>,
		effects: u8,
		contextual: bool,
		value_access: Option<&[u8]>,
	) -> bool {
		let owned = self
			.parameters
			.iter()
			.chain(self.return_layout)
			.any(|ty| ty.is_owned_handle_slot());
		let mode_matches = match (self.invoke, value_access) {
			(NativeInvoke::Value(_, access), Some(encoded)) => {
				owned
					&& !self.contextual
					&& !self.may_block()
					&& self.parameters.iter().chain(self.return_layout).all(|ty| {
						ty.is_integer() || *ty == ScalarType::Bool || ty.is_owned_handle_slot()
					}) && access.len() == self.parameters.len()
					&& access.len() == encoded.len()
					&& access
						.iter()
						.zip(encoded)
						.all(|(&kind, &raw)| kind as u8 == raw)
					&& self.parameters.iter().zip(access).all(|(&ty, &kind)| {
						ty.is_owned_handle_slot() == (kind != NativeValueAccess::Inline)
							&& !(ty.is_string_handle() && kind == NativeValueAccess::Mutable)
					})
			},
			(NativeInvoke::Job(_), None) => owned && !self.contextual && self.may_block(),
			(NativeInvoke::Direct(_), None) => !owned,
			_ => false,
		};
		mode_matches
			&& self.name == name
			&& return_layout.words().eq(self.return_layout.iter().copied())
			&& self.contextual == contextual
			&& self.effects == effects
			&& parameters.len() == self.parameters.len()
			&& parameters
				.iter()
				.zip(self.parameters)
				.all(|(&actual, &expected)| ScalarType::try_from(actual) == Ok(expected))
	}
}
