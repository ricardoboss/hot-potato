#pragma once

#include <cstddef>
#include <cstdint>
#include <span>
#include <string_view>
#include <vector>

namespace hotpotato
{
	enum class type : std::uint8_t
	{
		void_ = 0,
		bool_ = 1,
		i8 = 2,
		i16 = 3,
		i32 = 4,
		i64 = 5,
		u8 = 6,
		u16 = 7,
		u32 = 8,
		u64 = 9,
	};

	enum class opcode : std::uint8_t
	{
		push_constant = 1,
		load_local = 2,
		store_local = 3,
		convert = 4,
		binary = 5,
		call = 6,
		jump = 7,
		branch_false = 8,
		return_ = 9,
		return_void = 10,
	};

	enum class binary_operator : std::uint8_t
	{
		add = 0,
		subtract = 1,
		multiply = 2,
		divide = 3,
		remainder = 4,
		equal = 5,
		not_equal = 6,
		less = 7,
		less_or_equal = 8,
		greater = 9,
		greater_or_equal = 10,
	};

	struct function
	{
		std::string_view name;
		type return_type;
		std::uint16_t parameter_count;
		std::span<const std::uint8_t> slots;
		std::span<const std::uint8_t> code;
	};

	// The backing image must outlive the loaded program and every execution.
	struct program
	{
		std::vector<function> functions;
	};

	struct instruction
	{
		opcode op;
		std::uint64_t operand = 0;
		std::uint8_t first = 0;
		std::uint8_t second = 0;
	};

	bool load(std::span<const std::uint8_t> image, program& result, std::string_view& error);
	bool decode(std::span<const std::uint8_t> code, std::size_t& offset, instruction& result);
}
