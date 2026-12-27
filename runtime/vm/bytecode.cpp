#include "hotpotato/bytecode.hpp"
#include "hotpotato/scalar.hpp"

#include <algorithm>
#include <utility>

namespace hotpotato
{
	namespace
	{
		class reader
		{
		public:
			reader(std::span<const std::uint8_t> data, std::size_t offset = 0) : data_(data), offset_(offset) {}

			std::span<const std::uint8_t> take(std::size_t length)
			{
				if (!good_ || offset_ > data_.size() || length > data_.size() - offset_)
				{
					good_ = false;

					return {};
				}
				const auto bytes = data_.subspan(offset_, length);
				offset_ += length;

				return bytes;
			}

			std::uint64_t read(unsigned length)
			{
				const auto bytes = take(length);
				std::uint64_t value = 0;
				for (std::size_t i = 0; i < bytes.size(); ++i)
					value |= std::uint64_t{bytes[i]} << (i * 8);

				return value;
			}

			bool good() const { return good_; }
			std::size_t offset() const { return offset_; }

		private:
			std::span<const std::uint8_t> data_;
			std::size_t offset_;
			bool good_ = true;
		};

		bool valid_type(std::uint8_t value, bool allow_void = false)
		{
			return value <= static_cast<std::uint8_t>(type::u64) && (allow_void || value != 0);
		}

		bool validate(const function& fn, std::size_t function_count)
		{
			if (fn.code.empty())
				return false;
			std::vector<bool> boundaries(fn.code.size(), false);
			std::vector<std::uint64_t> jumps;
			std::size_t pc = 0;
			while (pc < fn.code.size())
			{
				boundaries[pc] = true;
				instruction ins{};
				if (!decode(fn.code, pc, ins))
					return false;
				switch (ins.op)
				{
				case opcode::push_constant:
					if (!valid_type(ins.first) || !valid_bits(static_cast<type>(ins.first), ins.operand))
						return false;
					break;
				case opcode::load_local:
				case opcode::store_local:
					if (ins.operand >= fn.slots.size())
						return false;
					break;
				case opcode::convert:
					if (!valid_type(ins.first) || !valid_type(ins.second))
						return false;
					break;
				case opcode::binary:
					if (ins.first > static_cast<std::uint8_t>(binary_operator::greater_or_equal) || !valid_type(ins.second))
						return false;
					break;
				case opcode::call:
					if (ins.operand >= function_count)
						return false;
					break;
				case opcode::jump:
				case opcode::branch_false:
					jumps.push_back(ins.operand);
					break;
				case opcode::return_:
					if (fn.return_type == type::void_)
						return false;
					break;
				case opcode::return_void:
					if (fn.return_type != type::void_)
						return false;
					break;
				}
			}

			return std::all_of(jumps.begin(), jumps.end(), [&](std::uint64_t target)
			{
				return target < boundaries.size() && boundaries[static_cast<std::size_t>(target)];
			});
		}
	}

	bool decode(std::span<const std::uint8_t> code, std::size_t& offset, instruction& result)
	{
		reader input(code, offset);
		result = {static_cast<opcode>(input.read(1))};
		switch (result.op)
		{
		case opcode::push_constant:
			result.first = static_cast<std::uint8_t>(input.read(1));
			result.operand = input.read(8);
			break;
		case opcode::load_local:
		case opcode::store_local:
		case opcode::call:
			result.operand = input.read(2);
			break;
		case opcode::convert:
		case opcode::binary:
			result.first = static_cast<std::uint8_t>(input.read(1));
			result.second = static_cast<std::uint8_t>(input.read(1));
			break;
		case opcode::jump:
		case opcode::branch_false:
			result.operand = input.read(4);
			break;
		case opcode::return_:
		case opcode::return_void:
			break;
		default:
			return false;
		}
		offset = input.offset();

		return input.good();
	}

	bool load(std::span<const std::uint8_t> image, program& result, std::string_view& error)
	{
		reader input(image);
		error = "invalid bytecode signature or version";
		if (input.read(4) != 0x43425048 || input.read(2) != 1)
			return false;

		error = "invalid function table";
		const auto count = input.read(2);
		if (!input.good() || count > (image.size() - input.offset()) / 12)
			return false;

		program loaded;
		loaded.functions.reserve(static_cast<std::size_t>(count));
		for (std::size_t i = 0; i < count; ++i)
		{
			const auto name = input.take(static_cast<std::size_t>(input.read(2)));
			const auto return_type = static_cast<std::uint8_t>(input.read(1));
			const auto parameters = static_cast<std::uint16_t>(input.read(2));
			const auto slots = input.take(static_cast<std::size_t>(input.read(2)));
			const auto code = input.take(static_cast<std::size_t>(input.read(4)));
			if (!input.good() || name.empty() || !valid_type(return_type, true) || parameters > slots.size()
				|| !std::all_of(slots.begin(), slots.end(), [](auto value) { return valid_type(value); }))
				return false;
			loaded.functions.push_back({std::string_view(reinterpret_cast<const char*>(name.data()), name.size()),
				static_cast<type>(return_type), parameters, slots, code});
		}

		if (input.offset() != image.size())
			return false;

		error = "invalid instruction or branch target";
		for (const auto& fn : loaded.functions)
			if (!validate(fn, loaded.functions.size()))
				return false;

		result = std::move(loaded);
		error = {};

		return true;
	}
}
