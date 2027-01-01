using HotPotato.Compiler.Ir;
using HotPotato.Syntax.Ast;

namespace HotPotato.Compiler.Semantics;

internal sealed partial class FunctionLowerer
{
	private InterfaceMember? ContractOperator(AstNode node)
	{
		var operands = node.Children.Select(NaturalType).ToArray();
		var candidates = operands.SelectMany(type => type?.GenericParameter?.Interfaces ?? [])
			.SelectMany(contract => contract.Contracts())
			.SelectMany(contract => contract.Members)
			.Where(operation => operation.Declaration.Kind == AstKind.Operator && operation.Name == node.Value && operation.Parameters.Count == operands.Length &&
			                    operation.Parameters.Select(parameter => parameter.Type.Name)
				                    .SequenceEqual(operands.Select(operand => operand?.Name)))
			.GroupBy(operation => operation.ReturnType.Name, StringComparer.Ordinal)
			.Select(group => group.First())
			.ToArray();
		if (candidates.Length > 1)
			Fail(node, "HP2004", $"Ambiguous interface operator '{node.Value}'.");

		return candidates.SingleOrDefault();
	}

	private FunctionSymbol? StructOperator(AstNode node)
	{
		var operands = node.Children.Select(NaturalType).ToArray();
		var candidates = operands.Select(type => type?.Structure).OfType<StructSymbol>().Distinct()
			.SelectMany(structure => structure.StaticMembers)
			.Where(operation => operation.Declaration.Kind == AstKind.Operator && operation.Declaration.Value == node.Value &&
			                    operation.Parameters.Select(parameter => parameter.Type).SequenceEqual(operands))
			.ToArray();
		if (candidates.Length > 1)
			Fail(node, "HP2004", $"Ambiguous struct operator '{node.Value}'.");

		return candidates.SingleOrDefault();
	}

	private BoundValue LowerStructOperator(AstNode node, FunctionSymbol operation)
	{
		var arguments = new List<IrSlot>();
		var borrows = new List<(BoundValue Value, LocalBinding? Binding)>();
		for (var index = 0; index < node.Children.Count; index++)
		{
			var operand = node.Children[index];
			var parameter = operation.Parameters[index];
			if (parameter is { Access: ParameterAccess.Borrow, Type.IsOwned: true, })
			{
				var borrow = BorrowValue(operand, mutable: false, parameter.Type);
				borrows.Add(borrow);
				arguments.AddRange(ConvertValue(borrow.Value, parameter.Type, operand).Slots);
			}
			else
				arguments.AddRange(ConvertValue(LowerExpression(operand, parameter.Type),
					parameter.Type, operand).Slots);
		}
		var result = NewValue(operation.ReturnType);
		Emit(new IrInstruction.Call(result.Slots, operation.Name, arguments, node.Span));
		foreach (var borrow in borrows.AsEnumerable().Reverse())
			EndBorrow(borrow, node);

		return result;
	}

	private ValueTypeSymbol ContractType(ValueTypeSymbol type)
	{
		if (type.GenericParameter is { } parameter &&
		    function.TypeSubstitutions?.TryGetValue(parameter.Name, out var substitution) == true)
			return substitution;

		return type;
	}

	private FunctionSymbol? ResolveGenericStaticMember(AstNode node)
	{
		if (node is not { Kind: AstKind.MemberAccess, Children: [{ Kind: AstKind.Identifier, Value: { } receiver, }], } ||
		    function.TypeSubstitutions is not { } substitutions || !substitutions.TryGetValue(receiver, out var type))
			return null;

		if (type.GenericParameter is not { } parameter)
			return declarations.StaticMember(type, node.Value!);

		var candidates = (parameter.Interfaces ?? []).SelectMany(contract => contract.Contracts())
			.SelectMany(contract => contract.Members)
			.Where(member => member.Declaration.Kind == AstKind.Function && member.Name == node.Value)
			.DistinctBy(member => (member.Name, member.ReturnType.Name,
				string.Join(",", member.Parameters.Select(argument => $"{argument.Access}:{argument.Type.Name}"))))
			.ToArray();
		if (candidates.Length != 1)
			Fail(node, "HP2004", $"No unique static member '{node.Value}' is guaranteed by '{receiver}'.");

		var operation = candidates.Single();

		return new($"$contract:{receiver}:{operation.Name}", ContractType(operation.ReturnType),
			[.. operation.Parameters.Select(argument => argument with { Type = ContractType(argument.Type), })],
			operation.Declaration, operation.Declaration, function.Scope);
	}

	private BoundValue LowerContractOperator(AstNode node, InterfaceMember operation)
	{
		var borrows = new List<(BoundValue Value, LocalBinding? Binding)>();
		for (var index = 0; index < node.Children.Count; index++)
		{
			var operand = node.Children[index];
			var parameter = operation.Parameters[index];
			if (parameter.Access == ParameterAccess.Borrow && NaturalType(operand)?.IsOwned == true)
				borrows.Add(BorrowValue(operand, mutable: false));
			else
				_ = LowerExpression(operand);
		}
		foreach (var borrow in borrows.AsEnumerable().Reverse())
			EndBorrow(borrow, node);

		return NewValue(ContractType(operation.ReturnType));
	}
}
