using HotPotato.Bytecode;
using HotPotato.Compiler;

namespace HotPotato.Website.Content;

public sealed record RunnableSample(byte[] Image, string Function, string Arguments, string Expected)
{
	public static RunnableSample Compile(string source, string function, string arguments, string expected)
	{
		var compilation = new CompilerService().Compile(source);
		if (compilation.Program is not { } program ||
		    !program.Functions.Any(candidate => candidate.Name == function))
			throw new InvalidOperationException(
				$"Runnable example {function} does not compile: " +
				$"{string.Join("; ", compilation.Diagnostics.Select(item => item.Message))}");

		return new(BytecodeEmitter.Emit(program).Bytes, function, arguments, expected);
	}
}
