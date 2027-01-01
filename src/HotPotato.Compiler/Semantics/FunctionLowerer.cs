using System.Diagnostics.CodeAnalysis;
using HotPotato.Compiler.Ir;
using HotPotato.Compiler.Types;
using HotPotato.Syntax;
using HotPotato.Syntax.Ast;

namespace HotPotato.Compiler.Semantics;

internal sealed partial class FunctionLowerer(
	FunctionSymbol function,
	Declarations declarations,
	List<SyntaxDiagnostic> diagnostics,
	List<EditorBorrowHint>? inferredBorrows = null,
	bool reportRedundantBorrows = false,
	List<EditorGenericHint>? inferredGenerics = null)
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
			var returns = function.ReturnType.Layout;
			var parameters = new List<IrSlot>();

			foreach (var parameter in function.Parameters)
			{
				var value = NewValue(parameter.Type, parameter.Name);
				Declare(new(parameter.Name,
						value,
						parameter.Declaration,
						parameter.Access == ParameterAccess.Borrow,
						parameter: true,
						access: parameter.Access),
					parameter.Declaration);
				parameters.AddRange(value.Slots);
			}

			if (function.ExternalEffects is { } effects)
				return new(function.Name, returns, parameters, [.. slots], [], function.Declaration.Span)
				{
					ExternalEffects = effects,
					ExternalContext = function.ExternalContext,
					ExternalValueAccess = !effects.HasFlag(NativeEffect.MayBlock) &&
					                      (function.ReturnType.IsOwned || function.Parameters.Any(p => p.Type.IsOwned))
						?
						[
							.. function.Parameters.SelectMany(p => p.Type.Layout.Select(word =>
								word.IsOwnedHandleSlot() ? (byte)p.Access : (byte)0))
						]
						: null,
				};

			current = NewBlock();
			InitializeConstructorStorage();
			LowerStatement(function.Body);

			if (current is not null)
			{
				if (function.ConfigurationConstructor is not null)
					FinishConstructor(function.Body);
				else
				{
					if (!function.ReturnType.IsVoid)
						Fail(function.Body, "HP2006", "Not every path returns a value.");

					ReleaseOwnedBindings(function.Body);
					Terminate(new IrTerminator.Return([], function.Body.Span));
				}
			}

			LeaveScope();
			if (function.IsGenericDefinition)
				return null;

			var debugResultType = function is
			{
				ConfigurationConstructor: null,
				EntryPoint: false,
				Initializer: false,
				ChildDescriptions: false,
			}
				? DebugResultType.Describe(function.ReturnType)
				: null;

			return new(function.Name,
				returns,
				parameters,
				[.. slots],
				[.. blocks.Select(block => block.Build())],
				function.Declaration.Span)
			{
				EntryPoint = function.EntryPoint,
				Initializer = Initializer(function),
				ChildDescriptions = function.ChildDescriptions,
				ConfigurationChanged = function.ConfigurationChanged,
				DebugResultType = debugResultType,
				DebugResultUsesInlineArray = debugResultType is not null && DebugResultType.ContainsInlineArray(function.ReturnType),
				DebugCallable = function.ConfigurationConstructor is null &&
				                function is
				                {
					                EntryPoint: false,
					                Initializer: false,
					                ChildDescriptions: false,
				                } &&
				                (function.ReturnType.Scalar is { } resultType && resultType.AllowsDebugInvocation() ||
				                 debugResultType is not null) &&
				                function.Parameters.All(parameter =>
					                parameter.Type.Scalar is { } type && type.AllowsDebugInvocation()) &&
				                function.Declaration.Children.Any(child =>
					                child is { Kind: AstKind.Visibility, Value: "public", }),
			};
		}
		catch (LoweringException)
		{
			return null;
		}
	}

	private static IrInitializer? Initializer(FunctionSymbol function)
	{
		if (!function.Initializer)
			return null;

		return function.InitializationError is { } error
			? new(error.DisplayName,
				error.TagType,
				[.. error.Cases.Values.OrderBy(member => member.Tag).Select(member => member.Name)])
			: new("void", PrimitiveType.U8, []);
	}

	private IrSlot NewSlot(PrimitiveType type, string? name = null)
	{
		if (slots.Count >= ushort.MaxValue)
			Fail(function.Declaration, "HP2002", "Function exceeds the bytecode slot limit.");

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
		foreach (var binding in scopes.Pop().Values.Reverse())
		{
			if (current is not null && binding is { OwnsValue: true, Moved: false })
				ReleaseOwnedValue(binding.Value, binding.Declaration, binding.MovedSlots);

			if (!binding.Read && (!binding.Parameter || binding.Access == ParameterAccess.Move))
				diagnostics.Add(new("HP2007", $"Local variable '{binding.Name}' is unused.", binding.Declaration.Span));
		}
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

	private ComponentFieldSymbol? FindField(string? name)
	{
		if (function.ClassContract is { DeclaringType.Name: var origin, } &&
		    origin != function.Component?.StateTypeName)
			return null;

		return name is not null && function.Component?.Fields.TryGetValue(name, out var field) == true ? field : null;
	}

	private FunctionSymbol? FindComponentMethod(string? name)
	{
		if (name is null || function.Component?.Methods.GetValueOrDefault(name) is not { } method)
			return null;

		if (function.ClassContract is not { } source)
			return method;

		if (!source.VisibleMethods.Contains(name))
			return null;

		if (method.ClassContract is { } target &&
		    target.DeclaringType != source.DeclaringType &&
		    method.Declaration.Children.All(child => child.Kind != AstKind.Visibility))
			return null;

		return method;
	}

	private void Declare(LocalBinding binding, AstNode node)
	{
		if (Find(binding.Name) is not null || function.GenericConstants?.ContainsKey(binding.Name) == true)
			Fail(node, "HP2003", $"Duplicate or shadowing local '{binding.Name}'.");

		scopes.Peek().Add(binding.Name, binding);
	}

	private ValueTypeSymbol TypeOf(AstNode node)
	{
		if (node is { Kind: AstKind.NumericType or AstKind.IntegerType, Children.Count: 0, } &&
		    PrimitiveTypes.TryParse(node.Value, out var primitive))
			return primitive;

		if (!declarations.TryValueType(node,
			    node,
			    out var type,
			    function.Scope,
			    allowDescription: true,
			    substitutions: function.TypeSubstitutions, constants: function.GenericConstants))
			throw new LoweringException();

		return type;
	}

	private BoundValue NewValue(ValueTypeSymbol type, string? name = null)
	{
		var words = new List<IrSlot>();

		for (var i = 0; i < type.Layout.Count; i++)
		{
			var wordName = name is null || type.Scalar is not null ? name : $"{name}[{i}]";
			words.Add(NewSlot(type.Layout[i], wordName));
		}

		return new(type, words);
	}

	private IrSlot Scalar(BoundValue value, AstNode node)
	{
		if (value.Type.Scalar is null || value.Slots.Count != 1)
			Fail(node, "HP2002", "A scalar value is required.");

		return value.Slots[0];
	}

	private BoundValue ConvertValue(BoundValue value, ValueTypeSymbol target, AstNode node)
	{
		if (value.Type == target)
			return value;

		if (value.Type.DescriptionClass is not null &&
		    target is { Scalar: PrimitiveType.ComponentDescription, DescriptionClass: null, })
			return value with { Type = target };

		if (!value.Type.IsOwned && !target.IsOwned && value.Type.Scalar is not null && target.Scalar is { } scalar)
			return BoundValue.Scalar(Convert(Scalar(value, node), scalar, node));

		Fail(node, "HP2002", $"Cannot convert {value.Type.Name} to {target.Name}.");

		return null!;
	}

	private void CopyValue(BoundValue target, BoundValue source, AstNode node)
	{
		for (var i = 0; i < target.Slots.Count; i++)
			Emit(new IrInstruction.Copy(target.Slots[i], source.Slots[i], node.Span));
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
