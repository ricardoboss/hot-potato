using HotPotato.Compiler.Ir;
using HotPotato.Compiler.Types;
using HotPotato.Syntax.Ast;

namespace HotPotato.Compiler.Semantics;

internal sealed partial class FunctionLowerer
{
	private bool IsJobSchedule(AstNode node) =>
		node is
		{
			Kind: AstKind.Call,
			Children: [{ Kind: AstKind.MemberAccess, Value: "Schedule", Children: [var receiver] }, ..],
		} &&
		declarations.IsSdkType(QualifiedName(receiver), "Core.Jobs.Job", function.Scope);

	private static IReadOnlyList<AstNode> JobArguments(AstNode node) =>
		node.Children.FirstOrDefault(child => child.Kind == AstKind.ArgumentList)?.Children ?? [];

	private FunctionSymbol JobTarget(AstNode node)
	{
		var arguments = JobArguments(node);
		if (arguments is not [{ Value: null, Children.Count: 1 }, ..])
			Fail(node, "HP2005", "Schedule requires a blocking native function.");

		var callee = arguments[0].Children[0];
		var target = ResolveFunction(callee);
		if (target is not { ExternalEffects: { } effects, ExternalContext: false } ||
		    (effects & 8) != 0 ||
		    target.Parameters.Count > 1 ||
		    target.Parameters.Any(parameter => parameter.Named ||
		                                       parameter.Access !=
		                                       (parameter.Type.IsOwned ? ParameterAccess.Move : ParameterAccess.Copy)))
			Fail(callee, "HP2002", "A job requires a blocking, context-free native function with one or no request.");

		if (!Declarations.SupportsEventPayload(target.ReturnType) ||
		    target.Parameters.Any(parameter => !Declarations.SupportsEventPayload(parameter.Type)))
			Fail(callee,
				"HP2002",
				"Native jobs containing native resources or component descriptions are not implemented yet.");

		return target;
	}

	private static ValueTypeSymbol JobRequest(FunctionSymbol target) =>
		target.Parameters is [var request] ? request.Type : PrimitiveType.Void;

	private BoundValue LowerJobSchedule(AstNode node)
	{
		if (function.Component is null || function.ChildDescriptions)
			Fail(node, "HP2002", "Job scheduling requires a live component.");

		var target = JobTarget(node);
		var request = JobRequest(target);
		var payload = new BoundValue(request, []);
		var arguments = JobArguments(node);
		var index = 1;

		if (!request.IsVoid)
		{
			if (arguments.Count <= index || arguments[index] is not { Value: null, Children.Count: 1 })
				Fail(node, "HP2005", "Schedule requires the native function's typed request.");

			var expression = arguments[index].Children[0];
			payload = ConvertValue(LowerExpression(expression, request), request, expression);
			index++;
		}

		List<(FunctionSymbol Handler, IrSlot? Rank)> completions = [];
		IrSlot? rank = null;
		IrSlot? utcDeadline = null;

		foreach (var argument in arguments.Skip(index))
		{
			var expression = argument.Children.Single();

			switch (argument.Value)
			{
				case "completion" when completions.Count == 0:
					LowerJobCompletions(expression, target.ReturnType, completions);

					break;
				case "at" when utcDeadline is null:
					utcDeadline = LowerUtcDeadline(expression);

					break;
				case "rank" when rank is null:
					rank = Scalar(
						ConvertValue(LowerExpression(expression, PrimitiveType.I32), PrimitiveType.I32, expression),
						expression);

					break;
				default:
					Fail(argument, "HP2005", "Expected named completion, rank or at argument.");

					break;
			}
		}

		if (completions.Count == 0)
			Fail(node, "HP2005", "Schedule requires a completion handler.");

		rank ??= EmitConstant(PrimitiveType.I32, 0, node);

		if (declarations.JobResult(request, node) is not { } type)
			throw new LoweringException();

		var status = NewSlot(PrimitiveType.U8);
		IReadOnlyList<IrSlot> returnedHandles =
		[
			.. payload.Slots.Where(slot => slot.Type.IsOwnedHandleSlot())
				.Select(slot => NewSlot(slot.Type.OptionalHandle()))
		];
		Emit(new IrInstruction.ScheduleJob(
			status,
			target.Name,
			rank,
			payload.Slots,
			[
				.. completions.Select(completion => (
					completion.Handler.Name,
					completion.Rank ?? rank,
					CompletionAccess(completion.Handler)))
			],
			node.Span)
		{
			JobOnly = target.JobOnly,
			UtcDeadline = utcDeadline,
			ReturnedHandles = returnedHandles,
		});

		return LowerAdmissionResult(node, type, payload, status, returnedHandles);
	}

	private IrSlot LowerUtcDeadline(AstNode expression)
	{
		var value = LowerExpression(expression, NaturalType(expression) ?? PrimitiveType.U64);
		var conversion = value.Type.Structure?.Name switch
		{
			"Core.Time.DateTime" => "$internal:$sdk:Core.Time.JobDeadline",
			"Core.Time.DateTimeOffset" => "$internal:$sdk:Core.Time.OffsetJobDeadline",
			_ => null,
		};

		if (conversion is null)
			return Scalar(ConvertValue(value, PrimitiveType.U64, expression), expression);

		var result = NewSlot(PrimitiveType.U64);
		Emit(new IrInstruction.Call([result], conversion, value.Slots, expression.Span));

		return result;
	}

	private void LowerJobCompletions(
		AstNode expression,
		ValueTypeSymbol result,
		List<(FunctionSymbol Handler, IrSlot? Rank)> completions)
	{
		if (expression.Kind == AstKind.Identifier)
		{
			completions.Add((JobCompletion(expression, result), null));

			return;
		}

		var calls = new Stack<AstNode>();

		while (expression is
		       {
			       Kind: AstKind.Call,
			       Children: [{ Kind: AstKind.MemberAccess, Value: "Connect", Children: [var receiver] }, ..],
		       })
		{
			calls.Push(expression);
			expression = receiver;
		}

		if (calls.Count == 0 ||
		    expression is not
		    {
			    Kind: AstKind.Type,
			    Value: { } eventType,
			    Children: [{ Kind: AstKind.GenericArguments, Children.Count: 1 }],
		    } ||
		    !declarations.IsSdkType(eventType, "Core.Events.Event", function.Scope))
			Fail(expression, "HP2002", "A job completion requires a handler or Event<T>.Connect(handler).");

		if (TypeOf(expression.Children[0].Children[0]) != result)
			Fail(expression, "HP2002", "The completion event must match the native function result.");

		HashSet<string> handlers = new(StringComparer.Ordinal);
		var consuming = false;

		foreach (var call in calls)
		{
			var arguments = JobArguments(call);
			if (arguments.Count is < 1 or > 2 ||
			    arguments[0] is not { Value: null, Children: [{ Kind: AstKind.Identifier }] })
				Fail(call, "HP2005", "Connect requires a method name and an optional named rank.");

			var callback = JobCompletion(arguments[0].Children[0], result);
			if (!handlers.Add(callback.Name))
				Fail(call, "HP2003", "Duplicate completion handler.");

			if (CompletionAccess(callback) == EventPayloadAccess.Move)
			{
				if (consuming)
					Fail(call, "HP2002", "A job may have at most one consuming completion handler.");

				consuming = true;
			}

			IrSlot? rank = null;
				if (arguments.Count == 2)
			{
				if (arguments[1] is not { Value: "rank", Children.Count: 1 })
					Fail(arguments[1], "HP2005", "Expected named rank argument.");

				var value = arguments[1].Children[0];
				rank = Scalar(ConvertValue(LowerExpression(value, PrimitiveType.I32), PrimitiveType.I32, value), value);
			}

			completions.Add((callback, rank));
		}
	}

	private static EventPayloadAccess CompletionAccess(FunctionSymbol handler) =>
		handler.Parameters.FirstOrDefault()?.Access switch
		{
			ParameterAccess.Move => EventPayloadAccess.Move,
			ParameterAccess.BorrowMutable => EventPayloadAccess.Mutable,
			_ => EventPayloadAccess.Read,
		};

	private FunctionSymbol JobCompletion(AstNode expression, ValueTypeSymbol result)
	{
		var completion = FindComponentMethod(expression.Value);
		if (completion is null ||
		    completion.Initializer ||
		    completion.ChildDescriptions ||
		    !completion.ReturnType.IsVoid ||
		    (result.IsVoid
			    ? completion.Parameters.Count != 0
			    : completion.Parameters is not [{ Type: var parameter, Access: var access }] ||
			      parameter != result ||
			      (access == ParameterAccess.Copy) == result.IsOwned) ||
		    !completion.Declaration.Children.Where(child => child.Kind == AstKind.Attributes)
			    .SelectMany(child => child.Children)
			    .Any(attribute => attribute.Value == "NonBlocking"))
			Fail(expression, "HP2002", "Completion must be a nonblocking instance method with the job result.");

		return completion;
	}
}
