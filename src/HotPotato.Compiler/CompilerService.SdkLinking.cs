using HotPotato.Compiler.Ir;
using HotPotato.Compiler.Semantics;

namespace HotPotato.Compiler;

public sealed partial class CompilerService
{
	private static void PruneUnusedSdkFunctions(List<IrFunction> functions, Declarations declarations)
	{
		bool IsLibraryFunction(IrFunction function) =>
			declarations.Functions[function.Name] is
			{
				Scope.Source.Package: "$sdk",
				Component: null,
				ClassContract: null,
				ExternalEffects: null,
				EntryPoint: false,
			};

		var byName = functions.ToDictionary(function => function.Name, StringComparer.Ordinal);
		var referenced = new HashSet<string>(StringComparer.Ordinal);
		var pending = new Stack<string>(
			functions.Where(function => !IsLibraryFunction(function)).Select(function => function.Name));

		while (pending.TryPop(out var name))
		{
			if (!referenced.Add(name) || !byName.TryGetValue(name, out var function))
				continue;

			foreach (var instruction in function.Blocks.SelectMany(block => block.Instructions))
			{
				var target = instruction switch
				{
					IrInstruction.Call call => call.Function,
					IrInstruction.BindCallback callback => callback.Function,
					IrInstruction.ConnectEvent connection => connection.Handler,
					IrInstruction.ScheduleJob job => job.Function,
					_ => null,
				};

				if (target is not null)
					pending.Push(target);
			}
		}

		functions.RemoveAll(function => IsLibraryFunction(function) && !referenced.Contains(function.Name));
	}
}
