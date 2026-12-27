#include "hotpotato/scalar.hpp"

#include <limits>

namespace hotpotato
{
	namespace
	{
		struct number
		{
			bool negative;
			std::uint64_t magnitude;
		};

		bool integer(type value_type)
		{
			return value_type >= type::i8 && value_type <= type::u64;
		}

		bool signed_type(type value_type)
		{
			return value_type >= type::i8 && value_type <= type::i64;
		}

		unsigned width(type value_type)
		{
			switch (value_type)
			{
			case type::i8:
			case type::u8: return 8;
			case type::i16:
			case type::u16: return 16;
			case type::i32:
			case type::u32: return 32;
			case type::i64:
			case type::u64: return 64;
			default: return 0;
			}
		}

		number unpack(type value_type, std::uint64_t bits)
		{
			const bool negative = signed_type(value_type) && (bits >> 63) != 0;

			return {negative, negative ? std::uint64_t{0} - bits : bits};
		}

		bool pack(type value_type, number value, std::uint64_t& bits)
		{
			if (!integer(value_type))
				return false;

			const auto size = width(value_type);
			const bool is_signed = signed_type(value_type);
			if (value.magnitude == 0)
				value.negative = false;
			if (value.negative && !is_signed)
				return false;

			const auto limit = is_signed
				? (std::uint64_t{1} << (size - 1)) - (value.negative ? 0u : 1u)
				: size == 64 ? std::numeric_limits<std::uint64_t>::max() : (std::uint64_t{1} << size) - 1;

			if (value.magnitude > limit)
				return false;

			bits = value.negative ? std::uint64_t{0} - value.magnitude : value.magnitude;

			return true;
		}

		int compare(number left, number right)
		{
			if (left.negative != right.negative)
				return left.negative ? -1 : 1;
			const int order = left.magnitude < right.magnitude ? -1 : left.magnitude > right.magnitude ? 1 : 0;

			return left.negative ? -order : order;
		}

		bool sum(number left, number right, number& result)
		{
			if (left.negative != right.negative)
			{
				result = left.magnitude >= right.magnitude
					? number{left.negative, left.magnitude - right.magnitude}
					: number{right.negative, right.magnitude - left.magnitude};

				return true;
			}

			if (left.magnitude > std::numeric_limits<std::uint64_t>::max() - right.magnitude)
				return false;

			result = {left.negative, left.magnitude + right.magnitude};

			return true;
		}
	}

	bool valid_bits(type value_type, std::uint64_t bits)
	{
		if (value_type == type::bool_)
			return bits <= 1;
		std::uint64_t canonical = 0;

		return pack(value_type, unpack(value_type, bits), canonical) && canonical == bits;
	}

	bool convert(type source, type target, std::uint64_t bits, std::uint64_t& result)
	{
		if (!valid_bits(source, bits))
			return false;
		if (source == target)
		{
			result = bits;

			return true;
		}

		return integer(source) && pack(target, unpack(source, bits), result);
	}

	bool evaluate(binary_operator op, type operand_type, std::uint64_t left, std::uint64_t right,
		std::uint64_t& result, std::string_view& error)
	{
		error = "invalid binary operands";
		if (!valid_bits(operand_type, left) || !valid_bits(operand_type, right))
			return false;
		if (operand_type == type::bool_ && op != binary_operator::equal && op != binary_operator::not_equal)
			return false;

		const auto a = unpack(operand_type, left);
		auto b = unpack(operand_type, right);
		const auto order = compare(a, b);
		switch (op)
		{
		case binary_operator::equal: result = order == 0; return true;
		case binary_operator::not_equal: result = order != 0; return true;
		case binary_operator::less: result = order < 0; return true;
		case binary_operator::less_or_equal: result = order <= 0; return true;
		case binary_operator::greater: result = order > 0; return true;
		case binary_operator::greater_or_equal: result = order >= 0; return true;
		default: break;
		}

		number value{};
		error = "integer overflow";
		switch (op)
		{
		case binary_operator::subtract:
			if (b.magnitude != 0)
				b.negative = !b.negative;
			[[fallthrough]];
		case binary_operator::add:
			if (!sum(a, b, value))
				return false;
			break;
		case binary_operator::multiply:
			if (a.magnitude != 0 && b.magnitude > std::numeric_limits<std::uint64_t>::max() / a.magnitude)
				return false;
			value = {a.negative != b.negative, a.magnitude * b.magnitude};
			break;
		case binary_operator::divide:
		case binary_operator::remainder:
			if (b.magnitude == 0)
			{
				error = "division by zero";

				return false;
			}
			value = op == binary_operator::divide
				? number{a.negative != b.negative, a.magnitude / b.magnitude}
				: number{a.negative, a.magnitude % b.magnitude};
			break;
		default:
			error = "unknown binary operator";

			return false;
		}

		return pack(operand_type, value, result);
	}
}
