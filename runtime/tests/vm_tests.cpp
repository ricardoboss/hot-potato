#include "hotpotato/scalar.hpp"
#include "hotpotato/vm.hpp"

#include <array>
#include <cstdlib>
#include <iostream>
#include <limits>

using namespace hotpotato;

namespace
{
	void check(bool condition, std::string_view message)
	{
		if (condition)
			return;
		std::cerr << message << '\n';
		std::exit(1);
	}

	void scalar_tests()
	{
		std::uint64_t value = 0;
		std::string_view error;
		check(evaluate(binary_operator::add, type::u8, 2, 3, value, error) && value == 5, "unsigned addition");
		check(!evaluate(binary_operator::add, type::u8, 255, 1, value, error), "u8 overflow");
		check(!evaluate(binary_operator::subtract, type::u64, 0, 1, value, error), "unsigned underflow");
		check(!evaluate(binary_operator::multiply, type::u64, std::numeric_limits<std::uint64_t>::max(), 2, value, error), "u64 overflow");
		check(!evaluate(binary_operator::divide, type::i64, std::uint64_t{1} << 63, UINT64_MAX, value, error), "signed division overflow");
		check(evaluate(binary_operator::remainder, type::i64, std::uint64_t{1} << 63, UINT64_MAX, value, error) && value == 0, "signed remainder edge");
		check(evaluate(binary_operator::subtract, type::i8, 3, 5, value, error) && value == UINT64_MAX - 1, "negative result");
		check(!evaluate(binary_operator::divide, type::u32, 1, 0, value, error), "division by zero");
		check(!convert(type::u32, type::u8, 256, value), "checked narrowing");
		check(!convert(type::i8, type::u8, UINT64_MAX, value), "negative to unsigned");
		check(convert(type::i8, type::i64, UINT64_MAX, value) && value == UINT64_MAX, "sign extension");
	}

	void loader_tests()
	{
		// function F() -> u32: push.constant u32 42; return
		const std::array<std::uint8_t, 31> bytes{
			'H', 'P', 'B', 'C', 1, 0, 1, 0,
			1, 0, 'F', 8, 0, 0, 0, 0, 11, 0, 0, 0,
			1, 8, 42, 0, 0, 0, 0, 0, 0, 0, 9,
		};
		program image;
		std::string_view error;
		check(load(bytes, image, error), "valid bytecode");
		const auto result = execute(image, 0, {});
		check(result.succeeded && result.has_value && result.bits == 42, "execute image");
		check(!load(std::span(bytes).first(bytes.size() - 1), image, error), "truncated image");
		auto corrupt = bytes;
		corrupt[20] = 255;
		check(!load(corrupt, image, error), "unknown opcode");
		corrupt = bytes;
		corrupt[20] = 7; // jump into the middle of an instruction
		corrupt[21] = 1;
		corrupt[22] = 0;
		check(!load(corrupt, image, error), "invalid branch target");
		check(!execute(image, 0, {}, execution_limits{1, 64, 1024, 4096}).succeeded, "instruction budget");
	}
}

int main()
{
	scalar_tests();
	loader_tests();
}
