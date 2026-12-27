#include "hotpotato/vm.hpp"

#include <algorithm>
#include <bit>
#include <charconv>
#include <filesystem>
#include <fstream>
#include <iostream>
#include <iterator>
#include <string>

namespace
{
	bool parse_argument(std::string_view text, std::uint64_t& value)
	{
		if (text.starts_with("-"))
		{
			std::int64_t signed_value = 0;
			const auto parsed = std::from_chars(text.data(), text.data() + text.size(), signed_value);
			value = std::bit_cast<std::uint64_t>(signed_value);

			return parsed.ec == std::errc{} && parsed.ptr == text.data() + text.size();
		}
		const auto parsed = std::from_chars(text.data(), text.data() + text.size(), value);

		return parsed.ec == std::errc{} && parsed.ptr == text.data() + text.size();
	}
}

int main(int argc, char** argv)
{
	if (argc < 3)
	{
		std::cerr << "Usage: hotpotato-vm <image.hpbc> <function> [arguments...]\n";

		return 1;
	}

	std::ifstream input(std::filesystem::path(argv[1]), std::ios::binary);
	if (!input)
	{
		std::cerr << "Cannot open bytecode image\n";

		return 1;
	}

	const std::vector<std::uint8_t> bytes((std::istreambuf_iterator<char>(input)), std::istreambuf_iterator<char>());
	hotpotato::program image;
	std::string_view error;
	if (!hotpotato::load(bytes, image, error))
	{
		std::cerr << error << '\n';

		return 1;
	}

	const auto fn = std::find_if(image.functions.begin(), image.functions.end(), [&](const auto& candidate)
	{
		return candidate.name == argv[2];
	});
	if (fn == image.functions.end())
	{
		std::cerr << "Function not found\n";

		return 1;
	}

	std::vector<std::uint64_t> arguments;
	for (int i = 3; i < argc; ++i)
	{
		std::uint64_t value = 0;
		const std::string_view argument(argv[i]);
		const auto position = static_cast<std::size_t>(i - 3);
		const auto signed_parameter = position < fn->parameter_count
			&& static_cast<hotpotato::type>(fn->slots[position]) >= hotpotato::type::i8
			&& static_cast<hotpotato::type>(fn->slots[position]) <= hotpotato::type::i64;

		if (!parse_argument(argument, value) || (argument.starts_with("-") && !signed_parameter)
			|| (signed_parameter && !argument.starts_with("-") && (value >> 63) != 0))
		{
			std::cerr << "Invalid argument: " << argument << '\n';

			return 1;
		}
		arguments.push_back(value);
	}

	const auto result = hotpotato::execute(image, static_cast<std::size_t>(fn - image.functions.begin()), arguments);
	if (!result.succeeded)
	{
		std::cerr << image.functions[result.function_index].name << " +" << result.offset << ": " << result.error << '\n';

		return 1;
	}

	if (result.has_value)
	{
		if (fn->return_type >= hotpotato::type::i8 && fn->return_type <= hotpotato::type::i64)
			std::cout << std::bit_cast<std::int64_t>(result.bits) << '\n';
		else if (fn->return_type == hotpotato::type::bool_)
			std::cout << (result.bits == 0 ? "false" : "true") << '\n';
		else
			std::cout << result.bits << '\n';
	}

	return 0;
}
