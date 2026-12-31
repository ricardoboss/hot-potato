using HotPotato.Compiler.Ir;
using HotPotato.Compiler.Types;
using HotPotato.Syntax.Ast;

namespace HotPotato.Compiler.Semantics;

internal sealed partial class FunctionLowerer
{
	private void LowerEventConnections(
		AstNode initializer,
		ComponentSymbol component,
		ComponentEventSymbol member,
		List<(ComponentEventSymbol Event, FunctionSymbol Handler, IrSlot Rank)> connections)
	{
		var expression = initializer.Children.Single();
		var calls = new Stack<(AstNode Call, IReadOnlyList<AstNode> Arguments)>();

		while (expression is
		       {
			       Kind: AstKind.Call,
			       Children:
			       [
				       { Kind: AstKind.MemberAccess, Value: "Connect", Children: [var receiver] },
				       { Kind: AstKind.ArgumentList, Children: var arguments },
			       ],
		       })
		{
			calls.Push((expression, arguments));
			expression = receiver;
		}

		if (calls.Count == 0 ||
		    expression is not
		    {
			    Kind: AstKind.Type,
			    Value: { } eventType,
			    Children: [{ Kind: AstKind.GenericArguments, Children: [var payload] }],
		    } ||
		    !declarations.IsSdkType(eventType, "Core.Events.Event", function.Scope))
		{
			Fail(initializer, "HP2002", "An event initializer requires Event<T>.Connect(handler).");

			throw new LoweringException();
		}

		if (TypeOf(payload) != member.Payload)
			Fail(payload, "HP2002", "The connection payload must match the declared event type.");

		var visibility = member.Declaration.Children.FirstOrDefault(child => child.Kind == AstKind.Visibility)?.Value;
		if (visibility != "public" &&
		    !(visibility == "internal" && component.Scope?.Source.Package == function.Scope?.Source.Package) &&
		    function.Component != component)
			Fail(initializer, "HP2004", $"Event '{member.Name}' is inaccessible.");

		HashSet<string> handlers = new(StringComparer.Ordinal);
		var consuming = false;

		foreach (var (call, arguments) in calls)
		{
			if (arguments.Count is < 1 or > 2 ||
			    arguments[0] is not { Value: null, Children: [{ Kind: AstKind.Identifier }] })
				Fail(call, "HP2005", "Connect requires a method name and an optional named rank.");

			var callback = arguments[0].Children[0];
			var handler = FindComponentMethod(callback.Value);
			if (handler is null ||
			    !handler.ReturnType.IsVoid ||
			    (member.Payload.IsVoid
				    ? handler.Parameters.Count != 0
				    : handler.Parameters is not [{ Type: var parameter, Access: var access }] ||
				      parameter != member.Payload ||
				      (access == ParameterAccess.Copy) == member.Payload.IsOwned) ||
			    handler.Declaration.Children.Where(child => child.Kind == AstKind.Attributes)
				    .SelectMany(child => child.Children)
				    .All(attribute => attribute.Value != "NonBlocking"))
				Fail(callback,
					"HP2002",
					"An event callback must be a nonblocking instance method with the event payload.");

			if (handler.Parameters is [{ Access: ParameterAccess.Move }])
			{
				if (consuming)
					Fail(callback, "HP2002", "An event may have at most one consuming handler.");

				consuming = true;
			}

			if (!handlers.Add(handler.Name))
				Fail(callback, "HP2003", $"Duplicate event subscription '{callback.Value}'.");

			IrSlot rank;

			if (arguments.Count == 2)
			{
				if (arguments[1] is not { Value: "rank", Children.Count: 1 })
					Fail(arguments[1], "HP2005", "Expected named rank argument.");

				var value = arguments[1].Children[0];
				rank = Scalar(ConvertValue(LowerExpression(value, PrimitiveType.I32), PrimitiveType.I32, value), value);
			}
			else
				rank = EmitConstant(PrimitiveType.I32, 0, call);

			connections.Add((member, handler, rank));
		}
	}

	private ComponentEventSymbol? FindEvent(AstNode node)
	{
		if (function.Component is not { } component)
			return null;

		var name = node switch
		{
			{ Kind: AstKind.Identifier } when component.StateTypeName == component.Name && Find(node.Value) is null =>
				node.Value,
			{ Kind: AstKind.MemberAccess, Children: [{ Kind: AstKind.Identifier, Value: "Description" }], } when
				component.StateTypeName != component.Name && Find("Description") is null => node.Value,
			_ => null,
		};

		return name is not null ? component.Events.GetValueOrDefault(name) : null;
	}

	private ComponentEventSymbol? FindEventEmission(AstNode node) =>
		node is
		{
			Kind: AstKind.Call,
			Children: [{ Kind: AstKind.MemberAccess, Value: "Emit", Children: [var receiver] }, ..],
		}
			? FindEvent(receiver)
			: null;

	private BoundValue LowerEventEmission(AstNode node, ComponentEventSymbol member)
	{
		var arguments = node.Children.FirstOrDefault(child => child.Kind == AstKind.ArgumentList)?.Children ?? [];
		var payload = new BoundValue(member.Payload, []);
		if (member.Payload.IsVoid ? arguments.Count != 0 : arguments.Count != 1 || arguments[0].Value is not null)
			Fail(node, "HP2005", "Emit requires exactly the declared event payload.");

		if (!member.Payload.IsVoid)
		{
			var expression = arguments[0].Children.Single();
			payload = ConvertValue(LowerExpression(expression, member.Payload), member.Payload, expression);
		}

		if (declarations.EventResult(member.Payload, node) is not { } type)
			throw new LoweringException();

		var status = NewSlot(PrimitiveType.U8);
		IReadOnlyList<IrSlot> returnedHandles =
		[
			.. payload.Slots.Where(slot => slot.Type.IsOwnedHandleSlot())
				.Select(slot => NewSlot(slot.Type.OptionalHandle())),
		];
		Emit(new IrInstruction.EmitEvent(status, member.Index, payload.Slots, node.Span)
		{
			ReturnedHandles = returnedHandles,
		});

		return LowerAdmissionResult(node, type, payload, status, returnedHandles);
	}

	private BoundValue LowerAdmissionResult(
		AstNode node,
		ValueTypeSymbol type,
		BoundValue payload,
		IrSlot status,
		IReadOnlyList<IrSlot> returnedHandles)
	{
		var result = NewValue(type);
		var enumeration = type.Enumeration!;
		var succeeded = NewBlock();
		var failed = NewBlock();
		var joined = NewBlock();
		var ok = EmitBinary(BinaryOperator.Equal, status, EmitConstant(PrimitiveType.U8, 0, node), node);
		Terminate(new IrTerminator.Branch(ok, succeeded.Id, failed.Id, node.Span));
		current = succeeded;
		CopyValue(result, BuildEnum(type, enumeration.Cases["Ok"], [], node), node);
		Terminate(new IrTerminator.Jump(joined.Id, node.Span));

		current = failed;
		var errorCase = enumeration.Cases["Error"];
		var rejected = NewValue(errorCase.Payload.Single());
		var fields = rejected.Type.Structure!.Fields;
		var error = FieldValue(rejected, fields["Error"]);
		var tag = EmitBinary(BinaryOperator.Subtract, status, EmitConstant(PrimitiveType.U8, 1, node), node);
		CopyValue(error, error with { Slots = [tag] }, node);

		if (!payload.Type.IsVoid)
		{
			if (returnedHandles.Count != 0)
			{
				var handleIndex = 0;
				List<IrSlot> recovered = [];

				foreach (var slot in payload.Slots)
				{
					if (!slot.Type.IsOwnedHandleSlot())
					{
						recovered.Add(slot);

						continue;
					}

					var returned = returnedHandles[handleIndex++];

					if (slot.Type != returned.Type)
					{
						var handle = NewSlot(slot.Type);
						Emit(new IrInstruction.Convert(handle, returned, node.Span));
						returned = handle;
					}

					recovered.Add(returned);
				}

				payload = payload with { Slots = recovered };
			}

			CopyValue(FieldValue(rejected, fields["Payload"]), payload, node);
		}

		CopyValue(result, BuildEnum(type, errorCase, [rejected], node), node);
		Terminate(new IrTerminator.Jump(joined.Id, node.Span));

		current = joined;

		return result;
	}
}
