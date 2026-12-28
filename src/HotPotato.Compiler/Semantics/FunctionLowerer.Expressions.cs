using System.Numerics;
using HotPotato.Compiler.Ir;
using HotPotato.Compiler.Types;
using HotPotato.Syntax.Ast;

namespace HotPotato.Compiler.Semantics;

internal sealed partial class FunctionLowerer
{
	private readonly Dictionary<int, BigInteger> known = [];

	private BoundValue LowerExpression(AstNode node, ValueTypeSymbol? context = null)
	{
		switch (node.Kind)
		{
			case AstKind.New when declarations.IsListType(node.Children[0], function.Scope):
				return LowerListConstruction(node);
			case AstKind.Array when context?.ListElement is not null:
				return LowerListLiteral(node, context);
			case AstKind.IndexAccess when NaturalType(node.Children[0])?.ListElement is not null:
				return LowerListIndex(node);
			case AstKind.New when node.Children[0] is { Kind: AstKind.Type, Value: { } description, Children.Count: 0, } &&
			                      declarations.FindComponents(description, function.Scope) is [var concrete]:
				return LowerDirectDescription(node, concrete);
			case AstKind.New:
				return declarations.IsSdkType(node.Children[0].Value, "Core.Components.Component", function.Scope)
					? BoundValue.Scalar(LowerComponentDescription(node))
					: LowerStructConstruction(node);
			case AstKind.Literal:
				return BoundValue.Scalar(LowerLiteral(node, context?.Scalar));
			case AstKind.Identifier when context?.Scalar == PrimitiveType.TimerCallback:
				return LowerCallback(node);
			case AstKind.Identifier:
			case AstKind.MemberAccess:
				return LowerIdentifier(node);
			case AstKind.Binary:
				return BoundValue.Scalar(LowerBinary(node, context?.Scalar));
			case AstKind.Unary when node.Value == "move":
				return LowerMove(node, context);
			case AstKind.Unary when node.Value == "try":
				return LowerTry(node);
			case AstKind.Unary:
				return BoundValue.Scalar(LowerUnary(node, context?.Scalar));
			case AstKind.Match:
				return LowerEnumMatch(node, context);
			case AstKind.Cast:
				if (!PrimitiveTypes.TryParse(node.Value, out var type) || !type.IsInteger())
					Unsupported(node, $"Cast to '{node.Value}'");

				return BoundValue.Scalar(Convert(Scalar(LowerExpression(node.Children.Single()), node),
					type,
					node,
					explicitCast: true));
			case AstKind.Call:
				var result = TryLowerEnumCall(node, context) ?? LowerCall(node);
				if (result is null)
					Fail(node, "HP2002", "A void call cannot produce a value.");

				return result;
			default:
				Unsupported(node, $"Expression '{node.Kind.DisplayName()}'");

				return null!;
		}
	}

	private BoundValue LowerDirectDescription(AstNode node, ComponentSymbol component)
	{
		if (node.Children.Skip(1).Any(child => child.Children.Count != 0))
			Unsupported(node, "Component description configuration");

		var type = new ValueTypeSymbol(PrimitiveType.ComponentDescription, null, DescriptionClass: component.Name);
		var target = NewValue(type);
		Emit(new IrInstruction.DescribeComponent(target.Slots.Single(), component.Name, node.Span));

		return target;
	}

	private IrSlot LowerComponentDescription(AstNode node)
	{
		var type = node.Children.FirstOrDefault();

		if (type is not
		    {
			    Kind: AstKind.Type,
			    Children:
			    [
				    {
					    Kind: AstKind.GenericArguments,
					    Children: [{ Kind: AstKind.Type, Children.Count: 0, } componentType],
				    }
			    ],
		    } ||
		    !declarations.IsSdkType(type.Value, "Core.Components.Component", function.Scope))
		{
			Unsupported(node, "Object construction");

			return null!;
		}

		if (node.Children.Skip(1).Any(child => child.Children.Count != 0))
			Unsupported(node, "Component configuration and child connections");

		var components = declarations.FindComponents(componentType.Value!, function.Scope);
		if (components.Length != 1)
			Fail(node, "HP2004", $"Unknown or ambiguous component type '{componentType.Value}'.");

		var target = NewSlot(PrimitiveType.ComponentDescription);
		Emit(new IrInstruction.DescribeComponent(target, components[0].Name, node.Span));

		return target;
	}

	private IrSlot LowerLiteral(AstNode node, PrimitiveType? context)
	{
		if (node.Value is "true" or "false")
			return EmitConstant(PrimitiveType.Bool, node.Value == "true" ? 1 : 0, node);

		if (!IntegerValue.TryParse(node.Value ?? "", out var value))
			Unsupported(node, $"Literal '{node.Value}'");

		var literalType = node.Children.Count == 0
			? context is { } expected && expected.IsInteger() ? expected : PrimitiveType.I32
			: TypeOf(node.Children.Single()).Scalar ?? throw new LoweringException();

		return EmitConstant(literalType, value, node);
	}

	private BoundValue LowerCallback(AstNode node)
	{
		var method = FindComponentMethod(node.Value);
		if (method is null ||
		    !method.ReturnType.IsVoid ||
		    method.Parameters is not [{ Type.Scalar: PrimitiveType.TimerTick, }] ||
		    !method.Declaration.Children.Where(child => child.Kind == AstKind.Attributes)
			    .SelectMany(child => child.Children)
			    .Any(attribute => attribute.Value == "NonBlocking"))
			Fail(node,
				"HP2002",
				"A timer callback must be a nonblocking instance method accepting one TimerTick " +
				"and returning void.");

		var target = NewSlot(PrimitiveType.TimerCallback);
		Emit(new IrInstruction.BindCallback(target, method.Name, node.Span));

		return BoundValue.Scalar(target);
	}

	private BoundValue LowerIdentifier(AstNode node)
	{
		if (node.Kind == AstKind.MemberAccess && node.Value == "Length" && NaturalType(node.Children[0])?.ListElement is not null)
			return LowerListLength(node);

		if (node.Kind == AstKind.MemberAccess &&
		    node.Value == "Timer" &&
		    NaturalType(node.Children[0])?.Scalar == PrimitiveType.TimerTick)
		{
			var eventValue = LowerExpression(node.Children[0]);
			var target = NewValue(PrimitiveType.TimerHandle);
			Emit(new IrInstruction.Call(target.Slots, "Core.Timers.TimerTick.Timer", eventValue.Slots, node.Span));

			return target;
		}

		if (node.Kind == AstKind.MemberAccess &&
		    node.Value == "Tick" &&
		    NaturalType(node.Children[0])?.Scalar == PrimitiveType.TimerHandle)
		{
			var timer = LowerExpression(node.Children[0]);
			var target = NewValue(PrimitiveType.EventHandle);
			Emit(new IrInstruction.Call(target.Slots, "Core.Timers.Timer.Tick", timer.Slots, node.Span));

			return target;
		}

		if (node is
		    {
			    Kind: AstKind.MemberAccess, Value: "Deadline", Children: [{ Kind: AstKind.Identifier, } receiver],
		    } &&
		    Find(receiver.Value) is { Value.Type.Scalar: PrimitiveType.TimerTick, } tick)
		{
			tick.Read = true;
			var deadline = NewSlot(PrimitiveType.U64);
			Emit(new IrInstruction.TimerDeadline(deadline, Scalar(tick.Value, node), node.Span));

			return BoundValue.Scalar(deadline);
		}

		if (node.Kind == AstKind.MemberAccess && NaturalType(node.Children[0])?.Structure is { })
			return SelectStructField(LowerExpression(node.Children[0]), node);

		var name = QualifiedName(node);
		var binding = Find(name);

		if (binding is not null)
		{
			if (binding.Value.Type.IsOwned)
			{
				RequireLive(binding, node);
				Fail(node, "HP2002", $"Owned value '{binding.Name}' must be moved or borrowed.");
			}

			binding.Read = true;

			return binding.Value;
		}

		if (FindField(name) is { } field)
		{
			var target = NewSlot(field.Field.Type);
			Emit(new IrInstruction.LoadField(target, field.Field, node.Span));

			return BoundValue.Scalar(target);
		}

		if (EnumMember(node) is { } member)
			return BuildEnum(new(null, null, member.Type), member.Case, [], node);

		if (ResolveGlobal(node) is { } global)
		{
			var target = NewSlot(global.Type);
			Emit(new IrInstruction.LoadGlobal(target, global.Name, node.Span));

			return BoundValue.Scalar(target);
		}

		Fail(node, "HP2004", $"Unknown identifier '{name}'.");

		return null!;
	}

	private IrSlot LowerBinary(AstNode node, PrimitiveType? context)
	{
		var op = node.Value switch
		{
			"+" => BinaryOperator.Add,
			"-" => BinaryOperator.Subtract,
			"*" => BinaryOperator.Multiply,
			"/" => BinaryOperator.Divide,
			"%" => BinaryOperator.Remainder,
			"==" => BinaryOperator.Equal,
			"!=" => BinaryOperator.NotEqual,
			"<" => BinaryOperator.Less,
			"<=" => BinaryOperator.LessOrEqual,
			">" => BinaryOperator.Greater,
			">=" => BinaryOperator.GreaterOrEqual,
			_ => (BinaryOperator?)null,
		};
		if (op is null)
			Unsupported(node, $"Operator '{node.Value}'");

		var leftNode = node.Children[0];
		var rightNode = node.Children[1];
		var expected = NaturalType(rightNode) ?? (context is { } scalar ? (ValueTypeSymbol)scalar : null);
		var left = Scalar(LowerExpression(leftNode, expected), leftNode);
		var right = Scalar(LowerExpression(rightNode, left.Type), rightNode);

		return EmitBinary(op.Value, left, right, node);
	}

	private IrSlot LowerUnary(AstNode node, PrimitiveType? context)
	{
		var child = node.Children.Single();

		if (node.Value == "-" &&
		    child is { Kind: AstKind.Literal, Children.Count: 0, } &&
		    IntegerValue.TryParse(child.Value ?? "", out var magnitude))
		{
			var type = context is { } expected && expected.IsInteger() ? expected : PrimitiveType.I32;

			return EmitConstant(type, -magnitude, node);
		}

		var operand = Scalar(LowerExpression(child, context is { } operandType ? (ValueTypeSymbol)operandType : null),
			child);

		switch (node.Value)
		{
			case "+" when operand.Type.IsInteger():
				return operand;
			case "-" when operand.Type.IsInteger():
				return EmitBinary(BinaryOperator.Subtract, EmitConstant(operand.Type, 0, node), operand, node);
			case "!" when operand.Type == PrimitiveType.Bool:
				return EmitBinary(BinaryOperator.Equal, operand, EmitConstant(PrimitiveType.Bool, 0, node), node);
			default:
				Unsupported(node, $"Unary operator '{node.Value}'");

				return null!;
		}
	}

	private BoundValue? LowerCall(AstNode node)
	{
		var callee = node.Children[0];
		if (callee.Kind == AstKind.MemberAccess && NaturalType(callee.Children[0])?.ListElement is not null)
			return LowerListCall(node);

		if (QualifiedName(callee) is null || node.Children.Any(child => child.Kind == AstKind.GenericArguments))
			Unsupported(node, "Indirect, member or generic calls");

		var target = ResolveFunction(callee);
		if (target is null)
			Fail(callee, "HP2004", $"Unknown function '{QualifiedName(callee)}'.");

		if (target.Initializer || target.ChildDescriptions)
			Fail(callee, "HP2002", "Component lifecycle methods are called by the runtime.");

		var arguments = node.Children.FirstOrDefault(child => child.Kind == AstKind.ArgumentList)?.Children ?? [];
		var values = new BoundValue?[target.Parameters.Count];
		var positional = 0;
		List<(BoundValue Value, LocalBinding? Binding)> borrows = [];

		if (callee.Kind == AstKind.MemberAccess &&
		    NativeMemberNamespace(NaturalType(callee.Children[0])?.Scalar) is not null)
		{
			values[0] = ConvertValue(LowerExpression(callee.Children[0]), target.Parameters[0].Type, callee);
			positional = 1;
		}

		foreach (var argument in arguments)
		{
			var index = argument.Value is { } name
				? Enumerable.Range(0, target.Parameters.Count)
					.FirstOrDefault(i => target.Parameters[i].Named && target.Parameters[i].Name == name, -1)
				: positional++;
			if (index < 0)
				Fail(argument, "HP2005", $"Unknown named argument '{argument.Value}' for '{target.Name}'.");

			if (index >= target.Parameters.Count || (argument.Value is null && target.Parameters[index].Named))
				Fail(argument, "HP2005", $"Too many positional arguments for '{target.Name}'.");

			if (values[index] is not null)
				Fail(argument, "HP2005", $"Argument '{target.Parameters[index].Name}' is supplied more than once.");

			var parameter = target.Parameters[index];
			var expected = parameter.Type;
			var expression = argument.Children.Single();
			if (parameter.Access is ParameterAccess.Borrow or ParameterAccess.BorrowMutable)
			{
				var mutable = parameter.Access == ParameterAccess.BorrowMutable;
				if (expression.Kind != AstKind.Unary || expression.Value != (mutable ? "borrow mutable" : "borrow"))
					Fail(expression, "HP2002", mutable ? "A mutable borrow is required." : "A read-only borrow is required.");

				var borrow = BorrowList(expression.Children.Single(), mutable);
				borrows.Add(borrow);
				values[index] = ConvertValue(borrow.Value, expected, argument);
			}
			else
				values[index] = ConvertValue(LowerExpression(expression, expected), expected, argument);
		}

		for (var i = 0; i < values.Length; i++)
		{
			if (values[i] is not null)
				continue;

			var parameter = target.Parameters[i];
			if (parameter.DefaultValue is null)
				Fail(node, "HP2005", $"Missing required argument '{parameter.Name}' for '{target.Name}'.");

			var value = NewSlot(parameter.Type.Scalar!.Value);
			Emit(new IrInstruction.LoadGlobal(value, parameter.DefaultKey(target.Name), node.Span));
			values[i] = BoundValue.Scalar(value);
		}

		var result = target.ReturnType.IsVoid ? null : NewValue(target.ReturnType);
		Emit(new IrInstruction.Call(result?.Slots ?? [],
			target.Name,
			[.. values.SelectMany(value => value!.Slots)],
			node.Span));
		foreach (var borrow in borrows.AsEnumerable().Reverse())
			EndListBorrow(borrow, node);

		return result;
	}

	private static string? NativeMemberNamespace(PrimitiveType? type) => type switch
	{
		PrimitiveType.TimerHandle => "Core.Timers.Timer",
		PrimitiveType.EventHandle => "Core.Events.Event",
		_ => null,
	};

	private FunctionSymbol? ResolveFunction(AstNode node)
	{
		if (node.Kind == AstKind.MemberAccess)
		{
			var receiver = node.Children[0];
			var prefix = NativeMemberNamespace(NaturalType(receiver)?.Scalar);
			if (prefix is null && declarations.IsSdkType(QualifiedName(receiver), "Core.Timers.Timer", function.Scope))
				prefix = "Core.Timers.Timer";

			if (prefix is not null)
				return declarations.Functions.GetValueOrDefault($"{prefix}.{node.Value}");
		}

		if (QualifiedName(node) is not { } name)
			return null;

		if (FindComponentMethod(name) is { } method)
			return method;

		var candidates = declarations.FindFunctions(name, function.Scope);
		if (candidates.Length > 1)
			Fail(node, "HP2004", $"Ambiguous function '{name}'; qualify its namespace.");

		return candidates.SingleOrDefault();
	}

	private GlobalSymbol? ResolveGlobal(AstNode node)
	{
		if (QualifiedName(node) is not { } name)
			return null;

		var candidates = declarations.FindGlobals(name, function.Scope);
		if (candidates.Length > 1)
			Fail(node, "HP2004", $"Ambiguous identifier '{name}'; qualify its namespace.");

		return candidates.SingleOrDefault();
	}

	private static string? QualifiedName(AstNode node) => node.Kind switch
	{
		AstKind.Identifier => node.Value,
		AstKind.MemberAccess when QualifiedName(node.Children[0]) is { } prefix => $"{prefix}.{node.Value}",
		_ => null,
	};

	private ValueTypeSymbol? NaturalType(AstNode node)
	{
		if (node.Kind == AstKind.New && declarations.IsListType(node.Children[0], function.Scope))
			return TypeOf(node.Children[0]);

		if (node.Kind == AstKind.IndexAccess && NaturalType(node.Children[0])?.ListElement is { } element)
			return element;

		if (node.Kind == AstKind.MemberAccess && node.Value == "Length" && NaturalType(node.Children[0])?.ListElement is not null)
			return PrimitiveType.U32;

		if (node.Kind == AstKind.MemberAccess &&
		    node.Value == "Timer" &&
		    NaturalType(node.Children[0])?.Scalar == PrimitiveType.TimerTick)
			return PrimitiveType.TimerHandle;

		if (node.Kind == AstKind.MemberAccess &&
		    node.Value == "Tick" &&
		    NaturalType(node.Children[0])?.Scalar == PrimitiveType.TimerHandle)
			return PrimitiveType.EventHandle;

		if (EnumMember(node) is { } enumMember && enumMember.Case.Payload.Count == 0)
			return new(null, null, enumMember.Type);

		if (node.Kind == AstKind.MemberAccess &&
		    NaturalType(node.Children[0])?.Structure is { } structure &&
		    structure.Fields.TryGetValue(node.Value!, out var member))
			return member.Type;

		if (node.Kind is AstKind.Identifier or AstKind.MemberAccess)
		{
			if (Find(QualifiedName(node)) is { } binding)
				return binding.Value.Type;
			if (FindField(QualifiedName(node)) is { } field)
				return field.Field.Type;
			if (ResolveGlobal(node) is { } global)
				return global.Type;
		}

		if (node is { Kind: AstKind.Literal, Children: [var literalType], } &&
		    PrimitiveTypes.TryParse(literalType.Value, out var type))
			return type;

		if (node.Kind == AstKind.Call && ResolveFunction(node.Children[0]) is { } called)
			return called.ReturnType;

		return null;
	}
}
