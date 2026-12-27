#pragma once

#include "hotpotato/bytecode.hpp"

namespace hotpotato
{
	bool valid_bits(type value_type, std::uint64_t bits);
	bool convert(type source, type target, std::uint64_t bits, std::uint64_t& result);
	bool evaluate(binary_operator op, type operand_type, std::uint64_t left, std::uint64_t right,
		std::uint64_t& result, std::string_view& error);
}
