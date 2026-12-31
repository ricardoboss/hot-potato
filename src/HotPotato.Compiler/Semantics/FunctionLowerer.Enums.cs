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
			var operand = arguments[i].Children.Single();
			var guarded = values.Any(value => value.Type.IsOwned);
			values.Add(ConvertValue(WithTemporaryGuard(guarded, () => LowerExpression(operand, expected)),
				expected, arguments[i]));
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

		if (type.Enumeration is { IsOwned: true, } enumeration)
		{
			var scalarOffset = 0;
			var handles = HandleSlots(value, enumeration);

			foreach (var slot in payload.SelectMany(field => field.Slots))
			{
				if (slot.Type.IsOwnedHandleSlot())
				{
					var target = handles[slot.Type.OptionalHandle()].Dequeue();
					Emit(slot.Type == target.Type
						? new IrInstruction.Copy(target, slot, node.Span)
						: new IrInstruction.Convert(target, slot, node.Span));

					continue;
				}

				var width = slot.Type.StorageWidth();
				Emit(new IrInstruction.CopyPacked(value.Slots[1], scalarOffset, slot, 0, width, node.Span));
				scalarOffset += width;
			}

			return value;
		}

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

		if (value.Type.Enumeration is { IsOwned: true, } enumeration)
		{
			var scalarOffset = 0;
			var handles = HandleSlots(value, enumeration);

			foreach (var type in @case.Payload)
			{
				var field = NewValue(type);

				foreach (var slot in field.Slots)
				{
					if (slot.Type.IsOwnedHandleSlot())
					{
						var source = handles[slot.Type.OptionalHandle()].Dequeue();
						Emit(slot.Type == source.Type
							? new IrInstruction.Copy(slot, source, node.Span)
							: new IrInstruction.Convert(slot, source, node.Span));

						continue;
					}

					var width = slot.Type.StorageWidth();
					Emit(new IrInstruction.CopyPacked(slot, 0, value.Slots[1], scalarOffset, width, node.Span));
					scalarOffset += width;
				}

				result.Add(field);
			}

			return result;
		}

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

	private static Dictionary<PrimitiveType, Queue<IrSlot>> HandleSlots(BoundValue value, EnumSymbol enumeration) =>
		value.Slots.Skip(enumeration.HandleOffset)
			.GroupBy(slot => slot.Type)
			.ToDictionary(group => group.Key, group => new Queue<IrSlot>(group));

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
		if (input?.IsResult != true || (recoveryScopes.Count == 0 && output?.IsResult != true))
			Fail(node, "HP2002", "try requires a Result value in a function returning Result.");

		var ok = input.Cases["Ok"];

		if (!input.Cases.TryGetValue("Error", out var error))
			return UnpackEnum(value, ok, node).SingleOrDefault() ?? new(PrimitiveType.Void, []);

		if (recoveryScopes.Count == 0 && !output!.Cases.ContainsKey("Error"))
			Fail(node, "HP2002", "A fallible result cannot propagate into Result<T, void>.");
		if (recoveryScopes.Count == 0 && temporaryGuard != 0)
			Unsupported(node, "Propagating through a partially evaluated expression");

		var succeeded = NewBlock();
		var failed = NewBlock();
		Terminate(new IrTerminator.Branch(IsCase(value, ok, node), succeeded.Id, failed.Id, node.Span));
		current = failed;
		var failure = UnpackEnum(value, error, node).Single();
		if (recoveryScopes.Count != 0)
			RouteScopedFailure(failure, node);
		else
		{
			var outputError = output!.Cases["Error"];
			failure = ConvertValue(failure, outputError.Payload.Single(), node);
			var returned = BuildEnum(function.ReturnType, outputError, [failure], node);
			ReleaseOwnedBindings(node);
			Terminate(new IrTerminator.Return(returned.Slots, node.Span));
		}

		current = succeeded;

		return UnpackEnum(value, ok, node).SingleOrDefault() ?? new(PrimitiveType.Void, []);
	}

	private BoundValue LowerEnumMatch(AstNode node, ValueTypeSymbol? context)
	{
		var subjectNode = node.Children[0];
		var local = FindLocalValue(subjectNode, out var owner);
		var borrowed = owner is not null && local is { Type: { IsOwned: true, Enumeration: not null } };
		var subject = borrowed ? local! : LowerExpression(subjectNode);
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

		var mutableBorrow = borrowed &&
		                    arms.Any(arm =>
		                    {
			                    var pattern = arm.Children[0];
			                    var member = enumeration.Cases[pattern.Value!];
			                    var owned = pattern.Children.Zip(member.Payload)
				                    .Where(pair => pair.Second.IsOwned && pair.First.Value != "_")
				                    .Select(pair => pair.First.Value!)
				                    .ToHashSet(StringComparer.Ordinal);

			                    return RequiresMutablePatternBorrow(arm.Children[^1], owned);
		                    });
		var borrow = borrowed ? BorrowValue(subjectNode, mutableBorrow) : default;
		if (borrowed)
			subject = borrow.Value;

		if (borrowed)
			temporaryGuard++;

		var target = NewOutcome(context);
		var before = OwnershipSnapshot();
		var configuration = ConfigurationSnapshot();

		for (var i = 0; i < arms.Count; i++)
		{
			RestoreOwnership(before);
			RestoreConfiguration(configuration);
			var arm = arms[i];
			var pattern = arm.Children[0];
			var @case = enumeration.Cases[pattern.Value!];
			BlockBuilder? next = null;

			if (i != arms.Count - 1)
			{
				var selected = NewBlock();
				next = NewBlock();
				Terminate(new IrTerminator.Branch(IsCase(subject!, @case, node), selected.Id, next.Id, node.Span));
				current = selected;
			}

			EnterScope();
			var payload = UnpackEnum(subject!, @case, arm);

			for (var j = 0; j < payload.Count; j++)
			{
				var binding = pattern.Children[j];

				if (binding.Value != "_")
				{
					var access = borrowed && payload[j].Type.IsOwned
						? mutableBorrow ? ParameterAccess.BorrowMutable : ParameterAccess.Borrow
						: ParameterAccess.Copy;
					Declare(new(binding.Value!,
							payload[j],
							binding,
							access != ParameterAccess.BorrowMutable,
							access: access),
						binding);
				}
				else if (!borrowed)
					ReleaseOwnedValue(payload[j], binding);
			}

			LowerOutcomeBody(arm.Children[^1], target);
			LeaveScope();
			current = next;
		}

		var result = FinishOutcome(target, node);
		if (borrowed)
		{
			EndBorrow(borrow, node);
			temporaryGuard--;
		}

		return result;
	}

	private bool RequiresMutablePatternBorrow(AstNode node, IReadOnlySet<string> names)
	{
		static string? Root(AstNode value) => value.Kind switch
		{
			AstKind.Identifier => value.Value,
			AstKind.MemberAccess or AstKind.IndexAccess => Root(value.Children[0]),
			_ => null,
		};

		if (node is { Kind: AstKind.Unary, Value: "borrow mutable", Children: [var target] } &&
		    Root(target) is { } borrowed &&
		    names.Contains(borrowed))
			return true;

		if (node is
		    {
			    Kind: AstKind.Call,
			    Children: [{ Kind: AstKind.MemberAccess, Value: "Add", Children: [var receiver] }, ..],
		    } &&
		    Root(receiver) is { } called &&
		    names.Contains(called))
			return true;

		if (node is { Kind: AstKind.Call, Children: [var callee, ..] } &&
		    ResolveFunction(callee) is { } calledFunction)
		{
			var positional = callee.Kind == AstKind.MemberAccess &&
			                 NativeMemberNamespace(NaturalType(callee.Children[0])?.Scalar) is not null ? 1 : 0;
			var arguments = node.Children.FirstOrDefault(child => child.Kind == AstKind.ArgumentList)?.Children ?? [];
			foreach (var argument in arguments)
			{
				var parameter = argument.Value is { } name
					? calledFunction.Parameters.FirstOrDefault(candidate => candidate.Named && candidate.Name == name)
					: calledFunction.Parameters.ElementAtOrDefault(positional++);

				if (parameter?.Access == ParameterAccess.BorrowMutable &&
				    Root(argument.Children.Single()) is { } root && names.Contains(root))
					return true;
			}
		}

		return node.Children.Any(child => RequiresMutablePatternBorrow(child, names));
	}
}
