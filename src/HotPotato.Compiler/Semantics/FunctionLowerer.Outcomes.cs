using HotPotato.Compiler.Ir;
using HotPotato.Compiler.Types;
using HotPotato.Syntax.Ast;

namespace HotPotato.Compiler.Semantics;

internal sealed partial class FunctionLowerer
{
	private sealed class OutcomeTarget(int depth, int guard, ValueTypeSymbol? context = null)
	{
		public int Depth { get; } = depth;
		public int Guard { get; } = guard;
		public ValueTypeSymbol? Context { get; } = context;
		public BlockBuilder? Block { get; set; }
		public BoundValue? Value { get; set; }
		public Dictionary<LocalBinding, OwnershipState>? Ownership { get; set; }
		public HashSet<int>? Configuration { get; set; }
	}

	private sealed class RecoveryScope(int depth, int guard)
	{
		public int Depth { get; } = depth;
		public int Guard { get; } = guard;
		public Dictionary<ValueTypeSymbol, OutcomeTarget> Errors { get; } = [];
	}

	private readonly Stack<OutcomeTarget> expressionTargets = [];
	private readonly Stack<RecoveryScope> recoveryScopes = [];
	private int temporaryGuard;

	private T WithTemporaryGuard<T>(bool guarded, Func<T> lower)
	{
		if (guarded)
			temporaryGuard++;

		try
		{
			return lower();
		}
		finally
		{
			if (guarded)
				temporaryGuard--;
		}
	}

	private OutcomeTarget NewOutcome(ValueTypeSymbol? context = null) =>
		new(scopes.Count, temporaryGuard, context);

	private void BranchOutcome(OutcomeTarget target, BoundValue value, AstNode node)
	{
		if (temporaryGuard != target.Guard)
			Unsupported(node, "Leaving an expression with partially evaluated owned temporaries or active borrows");

		target.Value ??= NewValue(target.Context ?? value.Type);
		if (target.Value.Type.IsVoid != value.Type.IsVoid)
			Fail(node, "HP2002", "Expression paths cannot mix void and value outcomes.");

		CopyValue(target.Value, ConvertValue(value, target.Value.Type, node), node);

		foreach (var scope in scopes.Take(scopes.Count - target.Depth))
		foreach (var binding in scope.Values.Reverse())
			if (binding is { OwnsValue: true, Moved: false })
				ReleaseOwnedValue(binding.Value, node, binding.MovedSlots);

		var ownership = scopes.Skip(scopes.Count - target.Depth)
			.SelectMany(scope => scope.Values)
			.Where(binding => binding.OwnsValue)
			.ToDictionary(binding => binding,
				binding => new OwnershipState(binding.Moved, new HashSet<int>(binding.MovedSlots),
					new HashSet<string>(binding.MovedProjections, StringComparer.Ordinal)));
		if (target.Ownership is null)
			target.Ownership = ownership;
		else
			RequireEquivalentOwnership(target.Ownership, node);

		if (target.Configuration is null)
			target.Configuration = ConfigurationSnapshot();
		else
			target.Configuration.IntersectWith(initializedConfiguration);

		target.Block ??= NewBlock();
		Terminate(new IrTerminator.Jump(target.Block.Id, node.Span));
	}

	private void ActivateOutcome(OutcomeTarget target)
	{
		current = target.Block;
		if (target.Ownership is { } ownership)
			RestoreOwnership(ownership);

		if (target.Configuration is { } configuration)
			RestoreConfiguration(configuration);
	}

	private BoundValue FinishOutcome(OutcomeTarget target, AstNode node)
	{
		ActivateOutcome(target);
		if (target.Value is null)
		{
			if (target.Context?.IsVoid == true)
				return new(PrimitiveType.Void, []);

			Fail(node, "HP2002", "An expression must have at least one reachable value or void outcome.");
		}

		return target.Value;
	}

	private void LowerYield(AstNode node)
	{
		if (!expressionTargets.TryPeek(out var target))
			Fail(node, "HP2002", "yield requires an enclosing expression block.");

		var value = LowerExpression(node.Children.Single(), target.Value?.Type ?? target.Context);
		if (value.Type.IsVoid)
			Fail(node, "HP2002", "yield requires a value.");

		BranchOutcome(target, value, node);
	}

	private void LowerOutcomeBody(AstNode body, OutcomeTarget target)
	{
		if (body.Kind is AstKind.Block or AstKind.Return)
		{
			expressionTargets.Push(target);
			LowerStatement(body);
			expressionTargets.Pop();

			if (current is not null)
				BranchOutcome(target, new(PrimitiveType.Void, []), body);

			return;
		}

		var context = target.Value?.Type ?? target.Context;
		var value = LowerExpression(body, context, allowVoid: true);
		if (current is not null)
			BranchOutcome(target, value, body);
	}

	private BoundValue LowerIfExpression(AstNode node, ValueTypeSymbol? context)
	{
		var condition = Scalar(ConvertValue(LowerExpression(node.Children[0], PrimitiveType.Bool),
			PrimitiveType.Bool, node.Children[0]), node.Children[0]);
		var whenTrue = NewBlock();
		var whenFalse = NewBlock();
		var target = NewOutcome(context);
		Terminate(new IrTerminator.Branch(condition, whenTrue.Id, whenFalse.Id, node.Span));
		var before = OwnershipSnapshot();
		var configuration = ConfigurationSnapshot();

		current = whenTrue;
		LowerOutcomeBody(node.Children[1], target);
		current = whenFalse;
		RestoreOwnership(before);
		RestoreConfiguration(configuration);
		LowerOutcomeBody(node.Children[2], target);

		return FinishOutcome(target, node);
	}

	private BoundValue LowerDoMatch(AstNode node, ValueTypeSymbol? context)
	{
		var success = NewOutcome();
		var recovery = new RecoveryScope(scopes.Count, temporaryGuard);
		recoveryScopes.Push(recovery);
		LowerOutcomeBody(node.Children[0], success);
		recoveryScopes.Pop();

		var result = NewOutcome(context);
		var errors = new HashSet<ValueTypeSymbol>();
		var hasSuccess = false;
		foreach (var arm in node.Children.Skip(1))
		{
			var pattern = arm.Children[0];
			OutcomeTarget outcome;
			AstNode? binding;
			if (pattern is { Kind: AstKind.DoErrorPattern, Value: "Error", Children: [var type, var name] })
			{
				var error = TypeOf(type);
				if (!recovery.Errors.TryGetValue(error, out outcome!))
					Fail(pattern, "HP2002", $"Error type '{error.Name}' cannot escape this do block.");

				if (!errors.Add(error))
					Fail(pattern, "HP2003", $"Duplicate error handler for '{error.Name}'.");

				binding = name;
			}
			else if (pattern is { Kind: AstKind.Pattern, Value: "Ok" })
			{
				if (hasSuccess)
					Fail(pattern, "HP2003", "Duplicate Ok arm.");

				hasSuccess = true;
				outcome = success;
				if (success.Value is null)
					Fail(pattern, "HP2002", "This do block cannot complete successfully.");

				var expectsPayload = !success.Value.Type.IsVoid;
				if (pattern.Children.Count != (expectsPayload ? 1 : 0) ||
				    pattern.Children.Any(child => child is not { Kind: AstKind.Pattern, Children.Count: 0 }))
					Fail(pattern, "HP2002", "Ok must bind or explicitly discard its success payload, if any.");

				binding = pattern.Children.SingleOrDefault();
			}
			else
			{
				Fail(pattern, "HP2002", "A do-match arm must be Ok or Error(Type binding).");
				return null!;
			}

			ActivateOutcome(outcome);
			EnterScope();
			if (binding is { Value: "_" })
				ReleaseOwnedValue(outcome.Value!, binding);
			else if (binding is not null)
				Declare(new(binding.Value!, outcome.Value!, binding, true), binding);

			LowerOutcomeBody(arm.Children[^1], result);
			LeaveScope();
		}

		if (errors.Count != recovery.Errors.Count)
			Fail(node, "HP2002", "A do-match must handle every possible error type.");

		if (!hasSuccess && success.Value is { } successful)
		{
			if (!successful.Type.IsVoid || (result.Value?.Type ?? context)?.IsVoid == false)
				Fail(node, "HP2002", "A do-match requires an Ok arm for a value-bearing outcome.");

			ActivateOutcome(success);
			BranchOutcome(result, successful, node);
		}

		return FinishOutcome(result, node);
	}

	private void RouteScopedFailure(BoundValue failure, AstNode node)
	{
		var scope = recoveryScopes.Peek();
		if (!scope.Errors.TryGetValue(failure.Type, out var target))
		{
			target = new(scope.Depth, scope.Guard, failure.Type);
			scope.Errors.Add(failure.Type, target);
		}

		BranchOutcome(target, failure, node);
	}
}
