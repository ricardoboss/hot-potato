#include "hotpotato/vm.hpp"
#include "hotpotato/scalar.hpp"

namespace hotpotato
{
	namespace
	{
		class machine
		{
		public:
			machine(const program& image, execution_limits limits) : image_(image), limits_(limits) {}

			execution_result run(std::size_t function_index, std::span<const std::uint64_t> arguments)
			{
				if (arguments.size() > limits_.stack_values)
					return {false, false, 0, "operand stack limit exceeded", function_index, 0};
				stack_.assign(arguments.begin(), arguments.end());
				if (function_index >= image_.functions.size() || arguments.size() != image_.functions[function_index].parameter_count)
					return {false, false, 0, "invalid function or argument count", function_index, 0};
				if (!invoke(function_index, 0))
					return fault_;
				const bool has_value = image_.functions[function_index].return_type != type::void_;

				return {true, has_value, has_value ? stack_.back() : 0, {}, function_index, 0};
			}

		private:
			const program& image_;
			execution_limits limits_;
			std::vector<std::uint64_t> stack_;
			std::vector<std::uint64_t> locals_;
			execution_result fault_;

			bool fail(std::size_t function_index, std::size_t pc, std::string_view error)
			{
				fault_ = {false, false, 0, error, function_index, pc};

				return false;
			}

			bool invoke(std::size_t index, std::size_t depth)
			{
				if (depth >= limits_.call_depth)
					return fail(index, 0, "call depth limit exceeded");
				const auto& fn = image_.functions[index];
				if (fn.parameter_count > stack_.size())
					return fail(index, 0, "not enough arguments");
				const auto stack_base = stack_.size() - fn.parameter_count;
				const auto local_base = locals_.size();
				if (fn.slots.size() > limits_.local_values - local_base)
					return fail(index, 0, "local storage limit exceeded");

				locals_.resize(local_base + fn.slots.size());
				for (std::size_t i = 0; i < fn.parameter_count; ++i)
				{
					const auto value = stack_[stack_base + i];
					if (!valid_bits(static_cast<type>(fn.slots[i]), value))
						return fail(index, 0, "argument value is outside its type");
					locals_[local_base + i] = value;
				}
				stack_.resize(stack_base);

				std::size_t pc = 0;
				while (pc < fn.code.size())
				{
					const auto instruction_offset = pc;
					if (limits_.instructions == 0)
						return fail(index, instruction_offset, "instruction limit exceeded");
					--limits_.instructions;

					instruction ins{};
					if (!decode(fn.code, pc, ins))
						return fail(index, instruction_offset, "invalid instruction");

					const auto push = [&](std::uint64_t value)
					{
						if (stack_.size() >= limits_.stack_values)
							return false;
						stack_.push_back(value);

						return true;
					};
					const auto pop = [&](std::uint64_t& value)
					{
						if (stack_.size() <= stack_base)
							return false;
						value = stack_.back();
						stack_.pop_back();

						return true;
					};

					std::uint64_t left = 0;
					std::uint64_t right = 0;
					std::uint64_t value = 0;
					std::string_view error;
					switch (ins.op)
					{
					case opcode::push_constant:
						if (!push(ins.operand))
							return fail(index, instruction_offset, "operand stack limit exceeded");
						break;
					case opcode::load_local:
						if (!push(locals_[local_base + static_cast<std::size_t>(ins.operand)]))
							return fail(index, instruction_offset, "operand stack limit exceeded");
						break;
					case opcode::store_local:
						if (!pop(value) || !valid_bits(static_cast<type>(fn.slots[static_cast<std::size_t>(ins.operand)]), value))
							return fail(index, instruction_offset, "invalid local store");
						locals_[local_base + static_cast<std::size_t>(ins.operand)] = value;
						break;
					case opcode::convert:
						if (!pop(left) || !convert(static_cast<type>(ins.first), static_cast<type>(ins.second), left, value))
							return fail(index, instruction_offset, "checked conversion failed");
						if (!push(value))
							return fail(index, instruction_offset, "operand stack limit exceeded");
						break;
					case opcode::binary:
						if (!pop(right) || !pop(left))
							return fail(index, instruction_offset, "operand stack underflow");
						if (!evaluate(static_cast<binary_operator>(ins.first), static_cast<type>(ins.second), left, right, value, error))
							return fail(index, instruction_offset, error);
						if (!push(value))
							return fail(index, instruction_offset, "operand stack limit exceeded");
						break;
					case opcode::call:
					{
						const auto callee = static_cast<std::size_t>(ins.operand);
						if (stack_.size() - stack_base < image_.functions[callee].parameter_count)
							return fail(index, instruction_offset, "not enough call arguments");
						if (!invoke(callee, depth + 1))
							return false;
						break;
					}
					case opcode::jump:
						pc = static_cast<std::size_t>(ins.operand);
						break;
					case opcode::branch_false:
						if (!pop(value) || value > 1)
							return fail(index, instruction_offset, "invalid branch condition");
						if (value == 0)
							pc = static_cast<std::size_t>(ins.operand);
						break;
					case opcode::return_:
						if (stack_.size() != stack_base + 1 || !valid_bits(fn.return_type, stack_.back()))
							return fail(index, instruction_offset, "invalid return value");
						locals_.resize(local_base);

						return true;
					case opcode::return_void:
						if (stack_.size() != stack_base)
							return fail(index, instruction_offset, "unbalanced operand stack");
						locals_.resize(local_base);

						return true;
					}
				}

				return fail(index, pc, "execution fell through the function");
			}
		};
	}

	execution_result execute(const program& image, std::size_t function_index,
		std::span<const std::uint64_t> arguments, execution_limits limits)
	{
		return machine(image, limits).run(function_index, arguments);
	}
}
