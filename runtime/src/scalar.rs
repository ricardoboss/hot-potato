use crate::instruction::BinaryOperator;

#[repr(u8)]
#[derive(Clone, Copy, Debug, Eq, PartialEq)]
pub enum ScalarType {
	Void,
	Bool,
	I8,
	I16,
	I32,
	I64,
	U8,
	U16,
	U32,
	U64,
	ComponentDescription,
	TimerTick,
	TimerHandle,
	EventHandle,
	TimerCallback,
	ListHandle,
	OptionalListHandle,
	StringHandle,
	OptionalStringHandle,
}

impl TryFrom<u8> for ScalarType {
	type Error = &'static str;

	fn try_from(value: u8) -> Result<Self, Self::Error> {
		match value {
			0 => Ok(Self::Void),
			1 => Ok(Self::Bool),
			2 => Ok(Self::I8),
			3 => Ok(Self::I16),
			4 => Ok(Self::I32),
			5 => Ok(Self::I64),
			6 => Ok(Self::U8),
			7 => Ok(Self::U16),
			8 => Ok(Self::U32),
			9 => Ok(Self::U64),
			10 => Ok(Self::ComponentDescription),
			11 => Ok(Self::TimerTick),
			12 => Ok(Self::TimerHandle),
			13 => Ok(Self::EventHandle),
			14 => Ok(Self::TimerCallback),
			15 => Ok(Self::ListHandle),
			16 => Ok(Self::OptionalListHandle),
			17 => Ok(Self::StringHandle),
			18 => Ok(Self::OptionalStringHandle),
			_ => Err("invalid scalar type"),
		}
	}
}

impl ScalarType {
	pub fn storage_width(self) -> usize {
		match self {
			Self::Void => 0,
			Self::Bool | Self::I8 | Self::U8 => 1,
			Self::I16 | Self::U16 | Self::TimerCallback => 2,
			Self::I32 | Self::U32 => 4,
			Self::I64
			| Self::U64
			| Self::TimerTick
			| Self::TimerHandle
			| Self::EventHandle
			| Self::ListHandle
			| Self::OptionalListHandle
			| Self::StringHandle
			| Self::OptionalStringHandle
			| Self::ComponentDescription => 8,
		}
	}

	pub(crate) fn read_packed(self, bytes: &[u8]) -> Result<u64, &'static str> {
		if bytes.len() != self.storage_width() || bytes.is_empty() {
			return Err("invalid packed value width");
		}

		let fill = if self.is_signed() && bytes.last().is_some_and(|byte| byte & 0x80 != 0) {
			0xff
		} else {
			0
		};
		let mut extended = [fill; 8];
		extended[..bytes.len()].copy_from_slice(bytes);
		let bits = u64::from_le_bytes(extended);
		self.valid_bits(bits)
			.then_some(bits)
			.ok_or("invalid packed value")
	}

	pub(crate) fn write_packed(self, bytes: &mut [u8], bits: u64) -> Result<(), &'static str> {
		if bytes.len() != self.storage_width() || !self.valid_bits(bits) {
			return Err("invalid packed store");
		}

		bytes.copy_from_slice(&bits.to_le_bytes()[..bytes.len()]);

		Ok(())
	}

	pub fn is_signed(self) -> bool {
		matches!(self, Self::I8 | Self::I16 | Self::I32 | Self::I64)
	}

	pub fn is_integer(self) -> bool {
		!matches!(
			self,
			Self::Void
				| Self::Bool | Self::ComponentDescription
				| Self::TimerTick
				| Self::TimerHandle
				| Self::EventHandle
				| Self::TimerCallback
				| Self::ListHandle
				| Self::OptionalListHandle
				| Self::StringHandle
				| Self::OptionalStringHandle
		)
	}

	pub(crate) fn is_owned_handle_slot(self) -> bool {
		matches!(
			self,
			Self::ListHandle
				| Self::OptionalListHandle
				| Self::StringHandle
				| Self::OptionalStringHandle
		)
	}

	pub(crate) fn is_string_handle(self) -> bool {
		matches!(self, Self::StringHandle | Self::OptionalStringHandle)
	}

	pub(crate) fn is_optional_handle(self) -> bool {
		matches!(self, Self::OptionalListHandle | Self::OptionalStringHandle)
	}

	pub(crate) fn optional_handle(self) -> Self {
		match self {
			Self::ListHandle | Self::OptionalListHandle => Self::OptionalListHandle,
			Self::StringHandle | Self::OptionalStringHandle => Self::OptionalStringHandle,
			_ => self,
		}
	}

	pub fn valid_bits(self, bits: u64) -> bool {
		match self {
			Self::Void => false,
			Self::Bool => bits <= 1,
			Self::I8 => i8::try_from(bits as i64).is_ok(),
			Self::I16 => i16::try_from(bits as i64).is_ok(),
			Self::I32 => i32::try_from(bits as i64).is_ok(),
			Self::I64 | Self::U64 => true,
			Self::U8 => u8::try_from(bits).is_ok(),
			Self::U16 => u16::try_from(bits).is_ok(),
			Self::U32 => u32::try_from(bits).is_ok(),
			Self::ComponentDescription => {
				(1..=u64::from(u16::MAX)).contains(&bits) || bits >> 32 != 0
			},
			Self::TimerTick => true,
			Self::TimerHandle | Self::EventHandle => bits != 0,
			Self::ListHandle | Self::StringHandle => bits >> 32 != 0,
			Self::OptionalListHandle | Self::OptionalStringHandle => bits == 0 || bits >> 32 != 0,
			Self::TimerCallback => (1..=u64::from(u16::MAX)).contains(&bits),
		}
	}

	pub(crate) fn can_convert_to(self, target: Self) -> bool {
		self != Self::Void
			&& target != Self::Void
			&& (self == target
				|| (self.is_integer() && target.is_integer())
				|| matches!(
					(self, target),
					(Self::ListHandle, Self::OptionalListHandle)
						| (Self::OptionalListHandle, Self::ListHandle)
						| (Self::StringHandle, Self::OptionalStringHandle)
						| (Self::OptionalStringHandle, Self::StringHandle)
				))
	}

	pub(crate) fn convert(self, target: Self, bits: u64) -> Result<u64, &'static str> {
		let error = "checked conversion failed";

		if !self.can_convert_to(target) || !self.valid_bits(bits) {
			return Err(error);
		}

		if self == target {
			return Ok(bits);
		}

		if matches!(
			(self, target),
			(Self::ListHandle, Self::OptionalListHandle)
				| (Self::OptionalListHandle, Self::ListHandle)
				| (Self::StringHandle, Self::OptionalStringHandle)
				| (Self::OptionalStringHandle, Self::StringHandle)
		) {
			return target.valid_bits(bits).then_some(bits).ok_or(error);
		}

		if !self.is_integer() || !target.is_integer() {
			return Err(error);
		}

		let bits = match (self.is_signed(), target.is_signed()) {
			(true, false) => u64::try_from(bits as i64).map_err(|_| error)?,
			(false, true) => i64::try_from(bits).map_err(|_| error)? as u64,
			_ => bits,
		};

		target.valid_bits(bits).then_some(bits).ok_or(error)
	}

	pub(crate) fn eval(
		self,
		operator: BinaryOperator,
		left: u64,
		right: u64,
	) -> Result<u64, &'static str> {
		let right_type = if operator.is_shift() { Self::U32 } else { self };

		if !self.valid_bits(left) || !right_type.valid_bits(right) {
			return Err("invalid binary operands");
		}

		if self == Self::Bool
			&& !matches!(operator, BinaryOperator::Equal | BinaryOperator::NotEqual)
		{
			return Err("invalid binary operands");
		}

		if operator.is_shift() {
			if !self.is_integer() {
				return Err("invalid binary operands");
			}

			let width = self.storage_width() * 8;
			if right >= width as u64 {
				return Err("shift count out of range");
			}

			return if operator == BinaryOperator::ShiftLeft {
				let pad = 64 - width;
				let shifted = (left << right) << pad;
				Ok(if self.is_signed() {
					((shifted as i64) >> pad) as u64
				} else {
					shifted >> pad
				})
			} else if self.is_signed() {
				Ok(((left as i64) >> right) as u64)
			} else {
				Ok(left >> right)
			};
		}

		match operator {
			BinaryOperator::BitAnd => return Ok(left & right),
			BinaryOperator::BitOr => return Ok(left | right),
			BinaryOperator::BitXor => return Ok(left ^ right),
			_ => {},
		}

		let order = if self.is_signed() {
			(left as i64).cmp(&(right as i64))
		} else {
			left.cmp(&right)
		};

		let comparison = match operator {
			BinaryOperator::Equal => Some(order.is_eq()),
			BinaryOperator::NotEqual => Some(order.is_ne()),
			BinaryOperator::Less => Some(order.is_lt()),
			BinaryOperator::LessOrEqual => Some(order.is_le()),
			BinaryOperator::Greater => Some(order.is_gt()),
			BinaryOperator::GreaterOrEqual => Some(order.is_ge()),
			_ => None,
		};

		if let Some(value) = comparison {
			return Ok(u64::from(value));
		}

		if right == 0 && matches!(operator, BinaryOperator::Divide | BinaryOperator::Remainder) {
			return Err("division by zero");
		}

		let result = if self.is_signed() {
			let (a, b) = (left as i64, right as i64);

			match operator {
				BinaryOperator::Add => a.checked_add(b),
				BinaryOperator::Subtract => a.checked_sub(b),
				BinaryOperator::Multiply => a.checked_mul(b),
				BinaryOperator::Divide => a.checked_div(b),
				BinaryOperator::Remainder if a == i64::MIN && b == -1 => Some(0),
				BinaryOperator::Remainder => a.checked_rem(b),
				_ => None,
			}
			.map(|value| value as u64)
		} else {
			match operator {
				BinaryOperator::Add => left.checked_add(right),
				BinaryOperator::Subtract => left.checked_sub(right),
				BinaryOperator::Multiply => left.checked_mul(right),
				BinaryOperator::Divide => left.checked_div(right),
				BinaryOperator::Remainder => left.checked_rem(right),
				_ => None,
			}
		};

		result
			.filter(|&value| self.valid_bits(value))
			.ok_or("integer overflow")
	}
}

#[cfg(test)]
mod tests {
	use super::*;

	#[test]
	fn checked_arithmetic() {
		use BinaryOperator::*;

		assert_eq!(ScalarType::U8.eval(Add, 2, 3), Ok(5));
		assert_eq!(ScalarType::U8.eval(Add, 255, 1), Err("integer overflow"));
		assert_eq!(
			ScalarType::U64.eval(Subtract, 0, 1),
			Err("integer overflow")
		);
		assert_eq!(
			ScalarType::U64.eval(Multiply, u64::MAX, 2),
			Err("integer overflow")
		);
		assert_eq!(
			ScalarType::I64.eval(Divide, i64::MIN as u64, u64::MAX),
			Err("integer overflow")
		);
		assert_eq!(
			ScalarType::I64.eval(Remainder, i64::MIN as u64, u64::MAX),
			Ok(0)
		);
		assert_eq!(ScalarType::I8.eval(Subtract, 3, 5), Ok((-2i64) as u64));
		assert_eq!(ScalarType::U32.eval(Divide, 1, 0), Err("division by zero"));
	}

	#[test]
	fn fixed_width_bit_operations() {
		use BinaryOperator::*;

		assert_eq!(ScalarType::U8.eval(BitAnd, 0xf0, 0x3c), Ok(0x30));
		assert_eq!(ScalarType::U8.eval(BitOr, 0x50, 0x0f), Ok(0x5f));
		assert_eq!(
			ScalarType::I8.eval(BitXor, u64::MAX, 0x7f),
			Ok((-128i64) as u64)
		);
		assert_eq!(ScalarType::U8.eval(ShiftLeft, 0xff, 1), Ok(0xfe));
		assert_eq!(
			ScalarType::I8.eval(ShiftLeft, 0x40, 1),
			Ok((-128i64) as u64)
		);
		assert_eq!(
			ScalarType::I8.eval(ShiftRight, (-128i64) as u64, 1),
			Ok((-64i64) as u64)
		);
		assert_eq!(ScalarType::U64.eval(ShiftRight, u64::MAX, 63), Ok(1));
		assert_eq!(
			ScalarType::U8.eval(ShiftRight, 1, 8),
			Err("shift count out of range")
		);
		assert_eq!(
			ScalarType::I64.eval(ShiftLeft, 1, 64),
			Err("shift count out of range")
		);
	}

	#[test]
	fn checked_conversion() {
		assert!(ScalarType::U32.convert(ScalarType::U8, 256).is_err());
		assert!(ScalarType::I8.convert(ScalarType::U8, u64::MAX).is_err());
		assert!(ScalarType::U64.convert(ScalarType::I64, u64::MAX).is_err());
		assert_eq!(
			ScalarType::I8.convert(ScalarType::I64, u64::MAX),
			Ok(u64::MAX)
		);
	}
}
