#pragma once

#include "hotpotato/bytecode.hpp"

namespace hotpotato
{
	struct execution_limits
	{
		std::size_t instructions = 1000000;
		std::size_t call_depth = 64;
		std::size_t stack_values = 1024;
		std::size_t local_values = 4096;
	};

	struct execution_result
	{
		bool succeeded = false;
		bool has_value = false;
		std::uint64_t bits = 0;
		std::string_view error;
		std::size_t function_index = 0;
		std::size_t offset = 0;
	};

	execution_result execute(const program& image, std::size_t function_index,
		std::span<const std::uint64_t> arguments, execution_limits limits = {});
}
