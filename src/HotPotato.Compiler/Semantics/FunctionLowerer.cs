using System.Diagnostics.CodeAnalysis;
using HotPotato.Compiler.Ir;
using HotPotato.Compiler.Types;
using HotPotato.Syntax;
using HotPotato.Syntax.Ast;

namespace HotPotato.Compiler.Semantics;

internal sealed partial class FunctionLowerer(
	FunctionSymbol function,
	Declarations declarations,
	List<SyntaxDiagnostic> diagnostics)
{
	private readonly List<IrSlot> slots = [];
	private readonly List<BlockBuilder> blocks = [];
	private readonly Stack<Dictionary<string, LocalBinding>> scopes = [];
	private BlockBuilder? current;

	public IrFunction? Lower()
	{
		try
		{
			EnterScope();
			IReadOnlyList<PrimitiveType> returns = function.ReturnType == PrimitiveType.Void
				? []
				: [function.ReturnType];
			var parameters = function.Parameters.Select(parameter =>
				{
					var slot = NewSlot(parameter.Type, parameter.Name);
					Declare(new(slot, parameter.Declaration, false, parameter: true), parameter.Declaration);

					return slot;
				})
				.ToArray();

			if (function.ExternalEffects is { } effects)
				return new(function.Name, returns, parameters, [.. slots], [], function.Declaration.Span)
				{
					ExternalEffects = effects,
				};

			current = NewBlock();
			LowerStatement(function.Body);

			if (current is not null)
			{
				if (function.ReturnType != PrimitiveType.Void)
					Fail(function.Body, "HP2006", "Not every path returns a value.");

				Terminate(new IrTerminator.Return([], function.Body.Span));
			}

			LeaveScope();

			return new(function.Name,
				returns,
				parameters,
				[.. slots],
				[.. blocks.Select(block => block.Build())],
				function.Declaration.Span)
			{
				EntryPoint = function.EntryPoint,
				NonBlocking = function.Declaration.Children.Where(child => child.Kind == AstKind.Attributes)
					.SelectMany(child => child.Children)
					.Any(attribute => attribute.Value == "NonBlocking"),
				DebugCallable = !function.EntryPoint &&
				                function.Declaration.Children.Any(child =>
					                child is { Kind: AstKind.Visibility, Value: "public", }) &&
				                function.Declaration.Children.Where(child => child.Kind == AstKind.Attributes)
					                .SelectMany(child => child.Children)
					                .Any(attribute => attribute.Value == "NonBlocking"),
			};
		}
		catch (LoweringException)
		{
			return null;
		}
	}

	private IrSlot NewSlot(PrimitiveType type, string? name = null)
	{
		var slot = new IrSlot(slots.Count, type, name);
		slots.Add(slot);

		return slot;
	}

	private BlockBuilder NewBlock()
	{
		var block = new BlockBuilder(blocks.Count);
		blocks.Add(block);

		return block;
	}

	private void Emit(IrInstruction instruction) =>
		(current ?? throw new InvalidOperationException("No active block.")).Instructions.Add(instruction);

	private void Terminate(IrTerminator terminator)
	{
		(current ?? throw new InvalidOperationException("No active block.")).Terminator = terminator;
		current = null;
	}

	private void EnterScope() => scopes.Push(new(StringComparer.Ordinal));

	private void LeaveScope()
	{
		foreach (var binding in scopes.Pop().Values)
			if (binding is { Parameter: false, Read: false, })
				diagnostics.Add(new("HP2007",
					$"Local variable '{binding.Slot.Name}' is unused.",
					binding.Declaration.Span));
	}

	private LocalBinding? Find(string? name)
	{
		if (name is null)
			return null;

		foreach (var scope in scopes)
			if (scope.TryGetValue(name, out var binding))
				return binding;

		return null;
	}

	private ComponentFieldSymbol? FindField(string? name) =>
		name is not null && function.Component?.Fields.TryGetValue(name, out var field) == true ? field : null;

	private void Declare(LocalBinding binding, AstNode node)
	{
		if (Find(binding.Slot.Name) is not null)
			Fail(node, "HP2003", $"Duplicate or shadowing local '{binding.Slot.Name}'.");

		scopes.Peek().Add(binding.Slot.Name!, binding);
	}

	private PrimitiveType TypeOf(AstNode node)
	{
		if (node is { Kind: AstKind.Type, Children.Count: 0, } &&
		    declarations.IsSdkType(node.Value, "Core.Components.ComponentDescription", function.Scope))
			return PrimitiveType.ComponentDescription;

		if (node is { Kind: AstKind.Type, Children.Count: 0, } &&
		    declarations.IsSdkType(node.Value, "Core.Timers.TimerTick", function.Scope))
			return PrimitiveType.TimerTick;

		if (!PrimitiveTypes.TryParse(node.Value, out var type) || node.Children.Count != 0)
			Unsupported(node, $"Type '{node.Value ?? node.Kind.DisplayName()}'");

		return type;
	}

	[DoesNotReturn]
	private void Unsupported(AstNode node, string feature) =>
		Fail(node, "HP2001", $"{feature} is not implemented yet.");

	[DoesNotReturn]
	private void Fail(AstNode node, string code, string message)
	{
		diagnostics.Add(new(code, message, node.Span));

		throw new LoweringException();
	}
}
