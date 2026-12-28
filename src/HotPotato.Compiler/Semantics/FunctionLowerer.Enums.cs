using HotPotato.Compiler.Ir;
using HotPotato.Compiler.Types;
using HotPotato.Syntax.Ast;

namespace HotPotato.Compiler.Semantics;

internal sealed partial class FunctionLowerer
{
	private (EnumSymbol Type, EnumCaseSymbol Case)? EnumMember(AstNode node)
	{
		if (node.Kind != AstKind.MemberAccess ||
		    QualifiedName(node.Children[0]) is not { } name ||
		    declarations.FindEnum(name, function.Scope, node) is not { } enumeration ||
		    !enumeration.Cases.TryGetValue(node.Value!, out var @case))
			return null;

		return (enumeration, @case);
	}

	private BoundValue? TryLowerEnumCall(AstNode node, ValueTypeSymbol? context)
	{
		var callee = node.Children[0];
		var enumeration = context?.Enumeration;
		EnumCaseSymbol? @case = null;

		if (callee.Kind == AstKind.Identifier)
			_ = enumeration?.Cases.TryGetValue(callee.Value!, out @case);
		else if (EnumMember(callee) is { } member)
		{
			enumeration = member.Type;
			@case = member.Case;
		}

		if (enumeration is null || @case is null)
			return null;

		var arguments = node.Children.FirstOrDefault(child => child.Kind == AstKind.ArgumentList)?.Children ?? [];
		if (arguments.Count != @case.Payload.Count)
			Fail(node, "HP2005", $"Enum case '{@case.Name}' expects {@case.Payload.Count} arguments.");

		var values = new List<BoundValue>();

		for (var i = 0; i < arguments.Count; i++)
		{
			if (arguments[i].Value is not null)
				Unsupported(arguments[i], "Named enum case arguments");

			var expected = @case.Payload[i];
			values.Add(ConvertValue(LowerExpression(arguments[i].Children.Single(), expected), expected, arguments[i]));
		}

		return BuildEnum(new(null, null, enumeration), @case, values, node);
	}

	private BoundValue BuildEnum(
		ValueTypeSymbol type,
		EnumCaseSymbol @case,
		IReadOnlyList<BoundValue> payload,
		AstNode node)
	{
		if (payload.Count != @case.Payload.Count)
			Fail(node, "HP2005", $"Enum case '{@case.Name}' expects {@case.Payload.Count} arguments.");

		var value = NewValue(type);
		Emit(new IrInstruction.Constant(value.Slots[0], checked((ulong)@case.Tag), node.Span));
		foreach (var word in value.Slots.Skip(1))
			Emit(new IrInstruction.Constant(word, 0, node.Span));

		var offset = 0;

		foreach (var field in payload)
		{
			if (field.Type.ByteCount == 0)
				continue;

			Emit(new IrInstruction.CopyPacked(value.Slots[1],
				offset,
				field.Slots[0],
				0,
				field.Type.ByteCount,
				node.Span));
			offset += field.Type.ByteCount;
		}

		return value;
	}

	private IReadOnlyList<BoundValue> UnpackEnum(BoundValue value, EnumCaseSymbol @case, AstNode node)
	{
		var result = new List<BoundValue>();
		var offset = 0;

		foreach (var type in @case.Payload)
		{
			var field = NewValue(type);
			if (type.ByteCount != 0)
				Emit(new IrInstruction.CopyPacked(field.Slots[0],
					0,
					value.Slots[1],
					offset,
					type.ByteCount,
					node.Span));

			result.Add(field);
			offset += type.ByteCount;
		}

		return result;
	}

	private IrSlot IsCase(BoundValue value, EnumCaseSymbol @case, AstNode node)
	{
		var tag = value.Slots[0];

		return EmitBinary(BinaryOperator.Equal, tag, EmitConstant(tag.Type, @case.Tag, node), node);
	}

	private BoundValue LowerTry(AstNode node)
	{
		var value = LowerExpression(node.Children.Single());
		var input = value.Type.Enumeration;
		var output = function.ReturnType.Enumeration;
		if (input?.IsResult != true || output?.IsResult != true)
			Fail(node, "HP2002", "try requires a Result value in a function returning Result.");

		var ok = input.Cases["Ok"];

		if (!input.Cases.TryGetValue("Error", out var error))
			return UnpackEnum(value, ok, node).SingleOrDefault() ?? new(PrimitiveType.Void, []);

		if (!output.Cases.TryGetValue("Error", out var outputError))
			Fail(node, "HP2002", "A fallible result cannot propagate into Result<T, void>.");
		var succeeded = NewBlock();
		var failed = NewBlock();
		Terminate(new IrTerminator.Branch(IsCase(value, ok, node), succeeded.Id, failed.Id, node.Span));
		current = failed;
		var failure = ConvertValue(UnpackEnum(value, error, node).Single(), outputError.Payload.Single(), node);
		var returned = BuildEnum(function.ReturnType, outputError, [failure], node);
		ReleaseOwnedBindings(node);
		Terminate(new IrTerminator.Return(returned.Slots, node.Span));

		current = succeeded;

		return UnpackEnum(value, ok, node).SingleOrDefault() ?? new(PrimitiveType.Void, []);
	}

	private BoundValue LowerEnumMatch(AstNode node, ValueTypeSymbol? context)
	{
		var subject = LowerExpression(node.Children[0]);
		var enumeration = subject.Type.Enumeration;
		if (enumeration is null)
			Unsupported(node, "Matching non-enum values");

		var arms = node.Children.Skip(1).ToList();
		HashSet<string> covered = new(StringComparer.Ordinal);

		foreach (var arm in arms)
		{
			var pattern = arm.Children[0];
			if (!enumeration.Cases.TryGetValue(pattern.Value!, out var @case))
				Fail(pattern,
					"HP2002",
					$"Enum case '{pattern.Value}' is not available in '{enumeration.DisplayName}'.");

			if (pattern.Children.Count != @case.Payload.Count ||
			    pattern.Children.Any(child => child.Kind != AstKind.Pattern || child.Children.Count != 0))
				Unsupported(pattern, "Nested and guarded enum match patterns");

			if (!covered.Add(@case.Name))
				Fail(pattern, "HP2003", $"Duplicate enum case '{@case.Name}'.");
		}

		if (covered.Count != enumeration.Cases.Count)
			Fail(node, "HP2002", "An enum match must cover every case.");

		var join = NewBlock();
		BoundValue? result = context is null ? null : NewValue(context);
		var before = OwnershipSnapshot();
		Dictionary<LocalBinding, bool>? joined = null;

		for (var i = 0; i < arms.Count; i++)
		{
			RestoreOwnership(before);
			var arm = arms[i];
			var pattern = arm.Children[0];
			var @case = enumeration.Cases[pattern.Value!];
			BlockBuilder? next = null;

			if (i != arms.Count - 1)
			{
				var selected = NewBlock();
				next = NewBlock();
				Terminate(new IrTerminator.Branch(IsCase(subject, @case, node), selected.Id, next.Id, node.Span));
				current = selected;
			}

			EnterScope();
			var payload = UnpackEnum(subject, @case, arm);

			for (var j = 0; j < payload.Count; j++)
			{
				var binding = pattern.Children[j];
				if (binding.Value != "_")
					Declare(new(binding.Value!, payload[j], binding, true), binding);
			}

			var expression = arm.Children[^1];
			var value = LowerExpression(expression, result?.Type);
			result ??= NewValue(value.Type);
			CopyValue(result, ConvertValue(value, result.Type, expression), expression);
			LeaveScope();
			if (joined is null)
				joined = OwnershipSnapshot();
			else
				RequireEquivalentOwnership(joined, arm);

			Terminate(new IrTerminator.Jump(join.Id, node.Span));
			current = next;
		}

		current = join;

		return result ?? throw new LoweringException();
	}
}
