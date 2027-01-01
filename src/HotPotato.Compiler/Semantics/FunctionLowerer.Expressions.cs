using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using HotPotato.Compiler.Ir;
using HotPotato.Compiler.Types;
using HotPotato.Syntax;
using HotPotato.Syntax.Ast;

namespace HotPotato.Compiler.Semantics;

internal sealed partial class FunctionLowerer
{
	private readonly Dictionary<int, BigInteger> known = [];

	private BoundValue LowerExpression(AstNode node, ValueTypeSymbol? context = null, bool allowVoid = false)
	{
		var guarded = node.Kind is AstKind.Array or AstKind.IndexAccess ||
		              node.Kind == AstKind.Binary &&
		              (NaturalType(node.Children[0])?.Scalar == PrimitiveType.StringHandle ||
		               NaturalType(node.Children[1])?.Scalar == PrimitiveType.StringHandle);
		if (guarded)
			temporaryGuard++;

		try
		{
			return LowerExpressionCore(node, context, allowVoid);
		}
		finally
		{
			if (guarded)
				temporaryGuard--;
		}
	}

	private BoundValue LowerExpressionCore(AstNode node, ValueTypeSymbol? context, bool allowVoid)
	{
		switch (node.Kind)
		{
			case AstKind.New when declarations.IsListType(node.Children[0], function.Scope):
				return LowerListConstruction(node);
			case AstKind.Array when context?.ListElement is not null:
				return LowerListLiteral(node, context);
			case AstKind.Array:
				return LowerArrayLiteral(node, context);
			case AstKind.IndexAccess when NaturalType(node.Children[0])?.FixedArray is not null:
				return LowerArrayIndex(node);
			case AstKind.IndexAccess when NaturalType(node.Children[0])?.ListElement is not null:
				return LowerListIndex(node);
			case AstKind.New
				when node.Children[0] is { Kind: AstKind.Type, Value: { } description, Children.Count: 0, } &&
				     declarations.FindComponents(description, function.Scope) is [var concrete]:
				return WithTemporaryGuard(true, () => LowerDirectDescription(node, concrete));
			case AstKind.New:
				return LowerStructConstruction(node);
			case AstKind.Literal when IsStringLiteral(node):
				return LowerStringLiteral(node);
			case AstKind.Literal:
				return BoundValue.Scalar(LowerLiteral(node, context?.Scalar));
			case AstKind.Identifier when context?.Scalar == PrimitiveType.TimerCallback:
				return LowerCallback(node);
			case AstKind.Identifier:
			case AstKind.MemberAccess:
				return LowerIdentifier(node, context);
			case AstKind.Binary when NaturalType(node.Children[0])?.Scalar == PrimitiveType.StringHandle ||
			                         NaturalType(node.Children[1])?.Scalar == PrimitiveType.StringHandle:
				return LowerStringEquality(node);
			case AstKind.Binary when function.IsGenericDefinition && ContractOperator(node) is { } operation:
				return LowerContractOperator(node, operation);
			case AstKind.Binary when StructOperator(node) is { } implementation:
				return LowerStructOperator(node, implementation);
			case AstKind.Binary:
				return BoundValue.Scalar(LowerBinary(node, context?.Scalar));
			case AstKind.Unary when node.Value == "move":
				return LowerMove(node, context);
			case AstKind.Unary when node.Value == "try":
				return LowerTry(node);
			case AstKind.Unary when node.Value is "borrow" or "borrow mutable":
				if (FindLocalValue(node.Children.Single(), out var owner) is { Type.IsOwned: true, } view &&
				    owner is not null)
					RejectOwnershipUse(node, owner, view, context, "This expression requires ownership, not a borrow.");

				Fail(node, "HP2002", "A borrow expression requires a borrowing context.");

				return null!;
			case AstKind.Unary when function.IsGenericDefinition && ContractOperator(node) is { } unaryContract:
				return LowerContractOperator(node, unaryContract);
			case AstKind.Unary when StructOperator(node) is { } unaryImplementation:
				return LowerStructOperator(node, unaryImplementation);
			case AstKind.Unary:
				return BoundValue.Scalar(LowerUnary(node, context?.Scalar));
			case AstKind.Match:
				return LowerEnumMatch(node, context);
			case AstKind.DoMatch:
				return LowerDoMatch(node, context);
			case AstKind.IfExpression:
				return LowerIfExpression(node, context);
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
				{
					if (!allowVoid)
						Fail(node, "HP2002", "A void call cannot produce a value.");

					return new(PrimitiveType.Void, []);
				}

				return result;
			default:
				Unsupported(node, $"Expression '{node.Kind.DisplayName()}'");

				return null!;
		}
	}

	private BoundValue LowerDirectDescription(AstNode node, ComponentSymbol component)
	{
		if (component.Constructor is null &&
		    node.Children.Any(child => child is { Kind: AstKind.ArgumentList, Children.Count: > 0, }))
			Fail(node, "HP2005", "This component does not declare a constructor with arguments.");

		var type = new ValueTypeSymbol(PrimitiveType.ComponentDescription, null, DescriptionClass: component.Name);
		var target = NewValue(type);
		List<IrSlot> values = [];
		var initialized = new HashSet<string>(StringComparer.Ordinal);
		HashSet<string> overrides = new(StringComparer.Ordinal);
		BoundValue? key = null;
		FunctionSymbol? failureHandler = null;
		List<(ComponentEventSymbol Event, FunctionSymbol Handler, IrSlot Rank)> connections = [];

		if (component.Constructor is { } constructor)
		{
			if (!ConstructorAccessible(component, constructor))
				Fail(node, "HP2004", "The component constructor is inaccessible.");

			if (LowerCall(node, constructor) is { } configuration)
				values.AddRange(configuration.Slots);
			initialized.UnionWith(component.Configuration.Keys);
		}
		else
			foreach (var property in component.Configuration.Values)
				values.AddRange(NewValue(property.Type).Slots);

		foreach (var initializer in node.Children.FirstOrDefault(child => child.Kind == AstKind.ObjectInitializer)
			         ?.Children ?? [])
		{
			if (initializer.Value == "Key")
			{
				if (!overrides.Add("Key"))
					Fail(initializer, "HP2003", "Duplicate component key initializer.");

				var expression = initializer.Children.Single();

				if (expression is { Kind: AstKind.Literal, Value: "null" })
					continue;

				key = LowerExpression(expression);
				if (key.Type.Structure?.IsValueKey != true)
					Fail(expression, "HP2002", "A component key requires a typed ValueKey<T>.");

				continue;
			}

			if (initializer.Value == "InitializationFailed" && component.StateTypeName != component.Name)
			{
				if (!overrides.Add("InitializationFailed"))
					Fail(initializer, "HP2003", "Duplicate initialization failure callback.");

				failureHandler = LowerInitializationFailureCallback(initializer, component);

				continue;
			}

			if (component.Events.TryGetValue(initializer.Value!, out var member))
			{
				if (!overrides.Add(member.Name))
					Fail(initializer, "HP2003", $"Duplicate event initializer '{member.Name}'.");

				LowerEventConnections(initializer, component, member, connections);

				continue;
			}

			if (!component.Configuration.TryGetValue(initializer.Value!, out var property) ||
			    !ConfigurationAccessible(component, property, "init"))
				Fail(initializer, "HP2004", $"Unknown or inaccessible configuration property '{initializer.Value}'.");

			if (!overrides.Add(property.Name))
				Fail(initializer, "HP2003", $"Duplicate initializer '{property.Name}'.");

			_ = initialized.Add(property.Name);
			var value = ConvertValue(LowerExpression(initializer.Children.Single(), property.Type),
				property.Type,
				initializer);
			CopyValue(ConfigurationValue(values, property), value, initializer);
		}

		foreach (var property in component.Configuration.Values
			         .Where(property => !initialized.Contains(property.Name)))
		{
			if (property.Initializer is null)
				Fail(node, "HP2002", $"Configuration property '{property.Name}' requires an initializer.");

			for (var word = 0; word < property.Type.Layout.Count; word++)
				Emit(new IrInstruction.LoadGlobal(
					values[property.Offset + word],
					component.ConfigurationDefault(property, word),
					node.Span));
		}

		if (key is not null)
			Emit(new IrInstruction.DescribeKeyed(target.Slots.Single(),
				component.Name,
				values,
				ValueTypeSymbol.StructuralIdentity(key.Type),
				key.Slots,
				node.Span));
		else if (values.Count == 0)
			Emit(new IrInstruction.DescribeComponent(target.Slots.Single(), component.Name, node.Span));
		else
			Emit(new IrInstruction.DescribeConfigured(target.Slots.Single(), component.Name, values, node.Span));

		foreach (var connection in connections)
			Emit(new IrInstruction.ConnectEvent(target.Slots.Single(),
				component.Name,
				connection.Event.Index,
				connection.Handler.Name,
				connection.Rank,
				node.Span)
			{
				Access = connection.Handler.Parameters.FirstOrDefault()?.Access switch
				{
					ParameterAccess.BorrowMutable => EventPayloadAccess.Mutable,
					ParameterAccess.Move => EventPayloadAccess.Move,
					_ => EventPayloadAccess.Read,
				},
			});

		if (failureHandler is not null)
			Emit(new IrInstruction.ConnectEvent(
				target.Slots.Single(),
				component.Name,
				IrInstruction.ConnectEvent.InitializationFailure,
				failureHandler.Name,
				EmitConstant(PrimitiveType.I32, 0, node),
				node.Span));

		return target;
	}

	private FunctionSymbol LowerInitializationFailureCallback(AstNode initializer, ComponentSymbol component)
	{
		var error = component.Methods.Values.SingleOrDefault(method => method.Initializer)?.InitializationError;
		if (error is null)
			Fail(initializer, "HP2002", "An infallible component cannot have an initialization failure callback.");

		if (error.Layout.Count != 1)
			Unsupported(initializer, "Initialization failure callbacks for payload-carrying error enums");

		var expression = initializer.Children.Single();
		var handler = expression.Kind == AstKind.Identifier ? FindComponentMethod(expression.Value) : null;
		if (handler is null ||
		    !handler.ReturnType.IsVoid ||
		    handler.Parameters is not [{ Type.Enumeration: var parameter, Access: ParameterAccess.Copy }] ||
		    parameter != error)
			Fail(expression,
				"HP2002",
				"An initialization failure callback must be a nonblocking parent method with the child's error type.");

		return handler;
	}

	private bool ConstructorAccessible(ComponentSymbol component, FunctionSymbol constructor)
	{
		var visibility = constructor.Declaration.Children
			.FirstOrDefault(child => child.Kind == AstKind.Visibility)
			?.Value;

		return visibility == "public" ||
		       visibility == "internal" && component.Scope?.Source.Package == function.Scope?.Source.Package ||
		       function.ConfigurationConstructor == component ||
		       function.Component?.Name == component.Name && component.StateTypeName == component.Name;
	}

	private bool ConfigurationAccessible(
		ComponentSymbol component,
		ConfigurationPropertySymbol property,
		string accessor)
	{
		var visibility = property.Declaration.Children.FirstOrDefault(child => child.Kind == AstKind.Visibility)?.Value;
		var accessorVisibility = property.Declaration.Children.First(child => child.Kind == AstKind.Accessor &&
		                                                                      child.Value == accessor)
			.Children.FirstOrDefault(child => child.Kind == AstKind.Visibility)
			?.Value;

		return Accessible(visibility) && (accessorVisibility is null || Accessible(accessorVisibility));

		bool Accessible(string? value) => value == "public" ||
		                                  value == "internal" &&
		                                  component.Scope?.Source.Package == function.Scope?.Source.Package ||
		                                  function.ConfigurationConstructor == component ||
		                                  function.Component?.Name == component.Name &&
		                                  component.StateTypeName == component.Name;
	}

	private ConfigurationPropertySymbol? FindConfiguration(AstNode node)
	{
		if (function.Component is not { } component)
			return null;

		var name = node switch
		{
			{ Kind: AstKind.Identifier, } when component.StateTypeName == component.Name && Find(node.Value) is null =>
				node.Value,
			{ Kind: AstKind.MemberAccess, Children: [{ Kind: AstKind.Identifier, Value: "Description", }], } when
				component.StateTypeName != component.Name && Find("Description") is null => node.Value,
			_ => null,
		};

		return name is not null &&
		       component.Configuration.TryGetValue(name, out var property) &&
		       ConfigurationAccessible(component, property, "get")
			? property
			: null;
	}

	private (LocalBinding Owner, ComponentSymbol Component, ConfigurationPropertySymbol Property)?
		FindDescriptionProperty(AstNode node)
	{
		if (node is not { Kind: AstKind.MemberAccess, Children: [{ Kind: AstKind.Identifier, } receiver], } ||
		    Find(receiver.Value) is not { Value.Type.DescriptionClass: { } description, } owner ||
		    !declarations.Components.TryGetValue(description, out var component) ||
		    !component.Configuration.TryGetValue(node.Value!, out var property) ||
		    !ConfigurationAccessible(component, property, "get"))
			return null;

		return (owner, component, property);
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
		    method.Parameters is not [{ Type.Scalar: PrimitiveType.TimerTick, }])
			Fail(node,
				"HP2002",
				"A timer callback must be a nonblocking instance method accepting one TimerTick " +
				"and returning void.");

		var target = NewSlot(PrimitiveType.TimerCallback);
		Emit(new IrInstruction.BindCallback(target, method.Name, node.Span));

		return BoundValue.Scalar(target);
	}

	private BoundValue LowerIdentifier(AstNode node, ValueTypeSymbol? context = null)
	{
		if (FindConstructorProperty(node) is { } constructorProperty)
			return ReadConstructorProperty(constructorProperty, node);

		if (FindConfiguration(node) is { } property)
		{
			var value = NewValue(property.Type);
			for (var word = 0; word < value.Slots.Count; word++)
				Emit(new IrInstruction.LoadConfiguration(value.Slots[word], property.Field(word), node.Span));

			return value;
		}

		if (FindDescriptionProperty(node) is { } descriptionProperty)
		{
			var (owner, descriptionComponent, configuredProperty) = descriptionProperty;
			RequireLive(owner, node, owner.Value);
			if (activeBorrows.Any(active => active.Binding == owner && active.Mutable))
				Fail(node, "HP2002", $"Value '{owner.Name}' is mutably borrowed.");

			owner.Read = true;
			var value = NewValue(configuredProperty.Type);
			for (var word = 0; word < value.Slots.Count; word++)
				Emit(new IrInstruction.ReadDescriptionConfiguration(value.Slots[word],
					owner.Value.Slots.Single(), descriptionComponent.Name, configuredProperty.Field(word), node.Span));

			return value;
		}

		if (node is { Kind: AstKind.MemberAccess, Value: "ByteLength" } &&
		    NaturalType(node.Children[0])?.Scalar == PrimitiveType.StringHandle)
			return LowerStringLength(node);

		if (node is { Kind: AstKind.MemberAccess, Value: "Length" } &&
		    NaturalType(node.Children[0])?.FixedArray is not null)
			return LowerArrayLength(node);

		if (node is { Kind: AstKind.MemberAccess, Value: "Length" } &&
		    NaturalType(node.Children[0])?.ListElement is not null)
			return LowerListLength(node);

		if (node is { Kind: AstKind.MemberAccess, Value: "Timer" } &&
		    NaturalType(node.Children[0])?.Scalar == PrimitiveType.TimerTick)
		{
			var eventValue = LowerExpression(node.Children[0]);
			var target = NewValue(PrimitiveType.TimerHandle);
			Emit(new IrInstruction.Call(target.Slots, "Core.Timers.TimerTick.Timer", eventValue.Slots, node.Span));

			return target;
		}

		if (node is { Kind: AstKind.MemberAccess, Value: "Tick" } &&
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
		{
			if (FindBorrowProjection(node, out var owner, out var region) is { } view &&
			    owner is not null && region is not null)
			{
				RequireLive(owner, node, region);
				if (activeBorrows.Any(active =>
					    active.Binding == owner && active.Mutable && RegionsOverlap(active.Region, region)))
					Fail(node, "HP2002", $"Value '{owner.Name}' is mutably borrowed.");

				if (view.Type.IsOwned)
					RejectOwnershipUse(node, owner, view, context, $"Owned field '{node.Value}' cannot be copied.");

				owner.Read = true;

				return view;
			}

			var aggregate = LowerExpression(node.Children[0]);
			var selected = SelectStructField(aggregate, node);

			if (!aggregate.Type.IsOwned)
				return selected;

			if (selected.Type.IsOwned)
				Fail(node, "HP2002", "Move an owned field from a named local.");

			var copy = NewValue(selected.Type);
			CopyValue(copy, selected, node);
			ReleaseOwnedValue(aggregate, node);

			return copy;
		}

		var name = QualifiedName(node);
		if (name is not null && function.GenericConstants?.TryGetValue(name, out var genericConstant) == true)
			return BoundValue.Scalar(genericConstant.Value is { } value
				? EmitConstant(genericConstant.Type, value, node)
				: NewSlot(genericConstant.Type));

		var binding = Find(name);

		if (binding is not null)
		{
			if (binding.Value.Type.IsOwned)
				RejectOwnershipUse(node, binding, binding.Value, context, $"Owned value '{binding.Name}' cannot be copied.");

			binding.Read = true;

			return binding.Value;
		}

		if (FindField(name) is { } field)
		{
			var target = NewSlot(field.Field.Type);
			Emit(new IrInstruction.LoadField(target, field.Field, node.Span));

			return BoundValue.Scalar(target);
		}

		if (node is { Kind: AstKind.Identifier, Value: "Description", } &&
		    function.Component is { } component &&
		    component.StateTypeName != component.Name)
			Unsupported(node, "Whole component description value access");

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

	[DoesNotReturn]
	private void RejectOwnershipUse(
		AstNode node,
		LocalBinding binding,
		BoundValue view,
		ValueTypeSymbol? context,
		string message)
	{
		RequireLive(binding, node, view);
		if (!binding.OwnsValue)
			Fail(node, "HP2002", $"Borrowed value '{binding.Name}' cannot transfer ownership.");

		RequireUnborrowed(binding, node, view);
		if (context is not null && view.Type != context &&
		    !(view.Type.DescriptionClass is not null &&
		      context is { Scalar: PrimitiveType.ComponentDescription, DescriptionClass: null, }))
			Fail(node, "HP2002", $"Cannot convert {view.Type.Name} to {context.Name}.");

		Fail(node, "HP2002", $"{message} Use 'move' to transfer ownership.");
	}

	private IrSlot LowerBinary(AstNode node, PrimitiveType? context)
	{
		if (node.Value is "&&" or "||")
			return LowerLogical(node);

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
			"&" => BinaryOperator.BitAnd,
			"|" => BinaryOperator.BitOr,
			"^" => BinaryOperator.BitXor,
			"<<" => BinaryOperator.ShiftLeft,
			">>" => BinaryOperator.ShiftRight,
			_ => (BinaryOperator?)null,
		};
		if (op is null)
			Unsupported(node, $"Operator '{node.Value}'");

		var leftNode = node.Children[0];
		var rightNode = node.Children[1];
		if (IntegerValue.IsShift(op.Value))
		{
			var shifted = Scalar(LowerExpression(leftNode, context is { } operandType ? operandType : null), leftNode);
			var count = Convert(Scalar(LowerExpression(rightNode, PrimitiveType.U32), rightNode),
				PrimitiveType.U32, rightNode);

			return EmitBinary(op.Value, shifted, count, node);
		}

		var expected = NaturalType(rightNode) ?? (context is { } scalar ? (ValueTypeSymbol)scalar : null);
		var left = Scalar(LowerExpression(leftNode, expected), leftNode);
		var right = Scalar(LowerExpression(rightNode, left.Type), rightNode);

		return EmitBinary(op.Value, left, right, node);
	}

	private IrSlot LowerLogical(AstNode node)
	{
		var leftNode = node.Children[0];
		var left = Convert(Scalar(LowerExpression(leftNode, PrimitiveType.Bool), leftNode),
			PrimitiveType.Bool,
			leftNode);
		var result = NewSlot(PrimitiveType.Bool);
		Emit(new IrInstruction.Copy(result, left, leftNode.Span));
		var rightBlock = NewBlock();
		var join = NewBlock();
		var conjunction = node.Value == "&&";
		Terminate(new IrTerminator.Branch(left,
			conjunction ? rightBlock.Id : join.Id,
			conjunction ? join.Id : rightBlock.Id,
			node.Span));

		var before = OwnershipSnapshot();
		var beforeConfiguration = ConfigurationSnapshot();
		current = rightBlock;
		var rightNode = node.Children[1];
		var right = Convert(Scalar(LowerExpression(rightNode, PrimitiveType.Bool), rightNode),
			PrimitiveType.Bool,
			rightNode);
		Emit(new IrInstruction.Copy(result, right, rightNode.Span));
		RequireEquivalentOwnership(before, node);
		initializedConfiguration.IntersectWith(beforeConfiguration);
		Terminate(new IrTerminator.Jump(join.Id, node.Span));
		current = join;

		return result;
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
			case "~" when operand.Type.IsInteger():
				var mask = operand.Type.IsSigned() ? -BigInteger.One : (BigInteger.One << operand.Type.BitWidth()) - 1;

				return EmitBinary(BinaryOperator.BitXor, operand, EmitConstant(operand.Type, mask, node), node);
			case "!" when operand.Type == PrimitiveType.Bool:
				return EmitBinary(BinaryOperator.Equal, operand, EmitConstant(PrimitiveType.Bool, 0, node), node);
			default:
				Unsupported(node, $"Unary operator '{node.Value}'");

				return null!;
		}
	}

	private BoundValue? LowerCall(AstNode node, FunctionSymbol? targetOverride = null)
	{
		var callee = node.Children[0];

		if (callee is { Kind: AstKind.MemberAccess, Value: "Clone" } &&
		    NaturalType(callee.Children[0])?.Scalar == PrimitiveType.StringHandle)
			return LowerStringClone(node);

		if (FindEventEmission(node) is { } member)
			return WithTemporaryGuard(true, () => LowerEventEmission(node, member));

		if (IsJobSchedule(node))
			return WithTemporaryGuard(true, () => LowerJobSchedule(node));

		if (callee.Kind == AstKind.MemberAccess && NaturalType(callee.Children[0])?.ListElement is not null)
			return WithTemporaryGuard(true, () => LowerListCall(node));

		if (targetOverride is null &&
		    QualifiedName(callee) is null)
			Unsupported(node, "Indirect, member or generic calls");

		var target = targetOverride ?? ResolveCall(node);
		if (target is null)
			Fail(callee, "HP2004", $"Unknown function '{QualifiedName(callee)}'.");

		if (target.JobOnly)
			Fail(callee, "HP2002", "Owned blocking native bindings must be scheduled as jobs.");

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

			var guarded = values.Any(value => value?.Type.IsOwned == true);
			if (parameter.Access is ParameterAccess.Borrow or ParameterAccess.BorrowMutable)
			{
				var mutable = parameter.Access == ParameterAccess.BorrowMutable;
				var explicitBorrow = expression is { Kind: AstKind.Unary, Value: "borrow" or "borrow mutable" };
				if (explicitBorrow && expression.Value != (mutable ? "borrow mutable" : "borrow") ||
				    expression is { Kind: AstKind.Unary, Value: "move" })
					Fail(expression,
						"HP2002",
						mutable ? "A mutable borrow is required." : "A read-only borrow is required.");

				var operand = explicitBorrow ? expression.Children.Single() : expression;
				if (!explicitBorrow)
					inferredBorrows?.Add(new(expression.Span, mutable));

				if (expected.IsOwned)
				{
					var borrow = WithTemporaryGuard(guarded, () => BorrowValue(operand, mutable, expected));
					borrows.Add(borrow);
					values[index] = ConvertValue(borrow.Value, expected, argument);
				}
				else
					values[index] = ConvertValue(WithTemporaryGuard(guarded, () => LowerExpression(operand, expected)),
						expected, argument);

				if (explicitBorrow && reportRedundantBorrows && function.Scope?.Source.Package != "$sdk")
					diagnostics.Add(new(
						EditorDiagnosticCodes.RedundantBorrow,
						"The parameter already specifies this borrow.",
						expression.Span with { Length = operand.Span.Start - expression.Span.Start, })
					{
						IsWarning = true,
					});
			}
			else
				values[index] = ConvertValue(WithTemporaryGuard(guarded, () => LowerExpression(expression, expected)),
					expected, argument);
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
			EndBorrow(borrow, node);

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
		if (ResolveGenericStaticMember(node) is { } member)
			return member;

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
		if (node.Kind is AstKind.Binary or AstKind.Unary && function.IsGenericDefinition && ContractOperator(node) is { } operation)
			return ContractType(operation.ReturnType);

		if (node.Kind is AstKind.Binary or AstKind.Unary && StructOperator(node) is { } implementation)
			return implementation.ReturnType;

		if (IsStringLiteral(node))
			return PrimitiveType.StringHandle;

		if (node is { Kind: AstKind.MemberAccess, Value: "ByteLength" } &&
		    NaturalType(node.Children[0])?.Scalar == PrimitiveType.StringHandle)
			return PrimitiveType.U32;

		if (node.Kind == AstKind.Call &&
		    node.Children[0] is { Kind: AstKind.MemberAccess, Value: "Clone", } clone &&
		    NaturalType(clone.Children[0])?.Scalar == PrimitiveType.StringHandle)
			return PrimitiveType.StringHandle;

		if (FindConstructorProperty(node) is { } constructorProperty)
			return constructorProperty.Type;

		if (FindConfiguration(node) is { } property)
			return property.Type;

		if (FindDescriptionProperty(node) is { } descriptionProperty)
			return descriptionProperty.Property.Type;

		if (node.Kind == AstKind.New && declarations.IsListType(node.Children[0], function.Scope))
			return TypeOf(node.Children[0]);

		if (node.Kind == AstKind.Array)
			return InferArrayLiteral(node);

		if (node.Kind == AstKind.IndexAccess && NaturalType(node.Children[0])?.FixedArray is { } array)
			return array.Element;

		if (node is { Kind: AstKind.MemberAccess, Value: "Length" } &&
		    NaturalType(node.Children[0])?.FixedArray is not null)
			return PrimitiveType.U32;

		if (node.Kind == AstKind.IndexAccess && NaturalType(node.Children[0])?.ListElement is { } element)
			return element;

		if (node is { Kind: AstKind.MemberAccess, Value: "Length" } &&
		    NaturalType(node.Children[0])?.ListElement is not null)
			return PrimitiveType.U32;

		if (node is { Kind: AstKind.MemberAccess, Value: "Timer" } &&
		    NaturalType(node.Children[0])?.Scalar == PrimitiveType.TimerTick)
			return PrimitiveType.TimerHandle;

		if (node is { Kind: AstKind.MemberAccess, Value: "Tick" } &&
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
			if (QualifiedName(node) is { } name && function.GenericConstants?.TryGetValue(name, out var constant) == true)
				return constant.Type;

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

		if (FindEventEmission(node) is { } memberEvent)
			return declarations.EventResult(memberEvent.Payload, node);

		if (IsJobSchedule(node))
			return declarations.JobResult(JobRequest(JobTarget(node)), node);

		if (node.Kind == AstKind.Call && ResolveCall(node) is { } called)
			return called.ReturnType;

		return null;
	}
}
