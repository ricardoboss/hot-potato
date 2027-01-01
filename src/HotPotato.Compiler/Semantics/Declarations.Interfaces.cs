using HotPotato.Compiler.Types;
using HotPotato.Syntax.Ast;

namespace HotPotato.Compiler.Semantics;

internal sealed partial class Declarations
{
	private readonly Dictionary<string, TypeDefinition> interfaces = new(StringComparer.Ordinal);
	private readonly Dictionary<PrimitiveType, IReadOnlyList<InterfaceSymbol>> primitiveInterfaces = [];
	private readonly Dictionary<PrimitiveType, List<FunctionSymbol>> primitiveMembers = [];

	private void CollectPrimitiveInterfaces(AstNode node, SourceScope? scope, bool trustedSdk)
	{
		if (!trustedSdk || !PrimitiveTypes.TryParse(node.Value, out var primitive))
		{
			Report(node, "HP2002", "Only the trusted SDK can declare primitive interface conformance.");

			return;
		}
		var methods = new List<FunctionSymbol>();
		foreach (var member in node.Children.Where(child => child.Kind == AstKind.Function))
			if (BindStaticMember(member, scope, primitive.DisplayName(), null) is { } method)
				methods.Add(method);

		var contracts = new List<InterfaceSymbol>();
		foreach (var reference in node.Children.Single(child => child.Kind == AstKind.InterfaceBases).Children)
		{
			if (ResolveInterface(reference, scope, null) is not { } contract)
				return;

			foreach (var inherited in contract.Contracts())
			foreach (var operation in inherited.Members)
			{
				if (operation.Declaration.Kind == AstKind.Operator
				    ? SupportsPrimitiveOperator(primitive, operation)
				    : methods.Any(method => Implements(method, operation)))
					continue;

				Report(reference, "HP2002", $"Primitive '{node.Value}' does not implement member '{operation.Name}'.");

				return;
			}
			contracts.Add(contract);
		}
		if (node.Children.Any(child => child.Kind is not (AstKind.Visibility or AstKind.InterfaceBases or AstKind.Function)))
		{
			Unsupported(node, "Additional primitive members");

			return;
		}
		if (!primitiveInterfaces.TryAdd(primitive, contracts))
			Report(node, "HP2003", $"Duplicate primitive interface declaration '{node.Value}'.");
		else
			primitiveMembers.Add(primitive, methods);
	}

	private static bool SupportsPrimitiveOperator(PrimitiveType primitive, InterfaceMember operation)
	{
		if (operation.Name == "~")
			return primitive.IsInteger() && operation.ReturnType.Scalar == primitive &&
			       operation.Parameters is [{ Type.Scalar: var operand, }] && operand == primitive;

		if (operation.Name is "<<" or ">>")
			return primitive.IsInteger() && operation.ReturnType.Scalar == primitive &&
			       operation.Parameters is [{ Type.Scalar: var operandType, }, { Type.Scalar: PrimitiveType.U32, }] &&
			       operandType == primitive;

		if (operation.Parameters.Count != 2 || operation.Parameters.Any(parameter => parameter.Type.Scalar != primitive))
			return false;

		if (operation.Name is "==" or "!=")
			return (primitive.IsInteger() || primitive == PrimitiveType.Bool) &&
			       operation.ReturnType.Scalar == PrimitiveType.Bool;

		if (!primitive.IsInteger())
			return false;

		return operation.Name switch
		{
			"<" or "<=" or ">" or ">=" => operation.ReturnType.Scalar == PrimitiveType.Bool,
			"+" or "-" or "*" or "/" or "%" or "&" or "|" or "^" => operation.ReturnType.Scalar == primitive,
			_ => false,
		};
	}

	private IEnumerable<InterfaceSymbol> InterfacesOf(ValueTypeSymbol type) =>
		type.GenericParameter?.Interfaces ?? type.Structure?.Interfaces ??
		(type.Scalar is { } scalar && primitiveInterfaces.TryGetValue(scalar, out var contracts) ? contracts : []);


	private FunctionSymbol? BindStaticMember(AstNode member, SourceScope? scope, string owner, StructSymbol? structure)
	{
		if (!HasModifier(member, "static") || Visibility(member) != "public" ||
		    member.Children.All(child => child.Kind != AstKind.Block))
		{
			Report(member, "HP2002", "A static member implementation must be public and static with a body.");

			return null;
		}
		if (BindMemberContract(member, scope, null) is not { } operation)
			return null;

		if (member.Kind == AstKind.Operator && operation.Parameters.All(parameter => parameter.Type.Structure != structure))
		{
			Report(member, "HP2002", "An operator must have at least one operand of its declaring type.");

			return null;
		}
		var name = member.Kind == AstKind.Operator
			? $"$operator:{owner}:{member.Value}:{operation.Parameters.Count}"
			: $"$static:{owner}:{member.Value}";
		if (Functions.ContainsKey(name))
		{
			Report(member, "HP2003", $"Duplicate static member '{member.Value}'.");

			return null;
		}
		if (BindFunction(member, scope, specializationName: name) is not { } function)
			return null;

		Functions.Add(name, function);

		return function;
	}

	private static bool Implements(FunctionSymbol function, InterfaceMember member) =>
		function.Declaration.Kind == member.Declaration.Kind && function.Declaration.Value == member.Name &&
		function.ReturnType == member.ReturnType &&
		function.Parameters.Select(parameter => (parameter.Type, parameter.Access))
			.SequenceEqual(member.Parameters.Select(parameter => (parameter.Type, parameter.Access)));

	public FunctionSymbol? StaticMember(ValueTypeSymbol receiver, string name)
	{
		IEnumerable<FunctionSymbol> members = receiver.Structure?.StaticMembers ??
			(receiver.Scalar is { } scalar && primitiveMembers.TryGetValue(scalar, out var primitive) ? primitive : []);

		return members.SingleOrDefault(member => member.Declaration.Kind == AstKind.Function &&
		                                        member.Declaration.Value == name);
	}

	private void CollectStructInterfaces(TypeDefinition definition, StructSymbol structure)
	{
		foreach (var member in definition.Declaration.Children.Where(child => child.Kind is AstKind.Operator or AstKind.Function))
			if (BindStaticMember(member, definition.Scope, structure.Name, structure) is { } function)
				structure.StaticMembers.Add(function);

		foreach (var reference in definition.Declaration.Children
			         .FirstOrDefault(child => child.Kind == AstKind.InterfaceBases)?.Children ?? [])
		{
			if (ResolveInterface(reference, definition.Scope, null) is not { } contract)
				continue;

			var complete = true;
			foreach (var inherited in contract.Contracts())
			foreach (var operation in inherited.Members)
			{
				if (structure.StaticMembers.Any(function => Implements(function, operation)))
					continue;

				Report(reference, "HP2002",
					$"Struct '{definition.Declaration.Value}' does not implement member '{operation.Name}' of '{inherited.Name}'.");
				complete = false;
			}
			if (complete)
				structure.Interfaces.Add(contract);
		}
	}

	private void PredeclareInterface(AstNode node, SourceScope? scope)
	{
		var key = Key(node, scope);
		if (!interfaces.TryAdd(key, new(key, node, scope)))
			Report(node, "HP2003", $"Duplicate interface '{node.Value}'.");
	}

	private void ValidateInterface(AstNode node, SourceScope? scope)
	{
		if (!interfaces.TryGetValue(Key(node, scope), out var definition) || definition.Declaration != node)
			return;

		var arguments = InterfaceParameters(node).Select(parameter =>
			new ValueTypeSymbol(null, null, GenericParameter: new(parameter.Value!, GenericTypeConstraint.None)))
			.ToArray();
		_ = BindInterface(definition, arguments, node, []);
	}

	private static IReadOnlyList<AstNode> InterfaceParameters(AstNode declaration) =>
		declaration.Children.FirstOrDefault(child => child.Kind == AstKind.GenericParameters)?.Children ?? [];

	private InterfaceSymbol? ResolveInterface(
		AstNode reference,
		SourceScope? scope,
		IReadOnlyDictionary<string, ValueTypeSymbol>? substitutions,
		HashSet<string>? active = null)
	{
		var definitions = Find(interfaces.Values, reference.Value!, scope,
			definition => (definition.Declaration, definition.Scope));
		if (definitions is not [var definition])
		{
			Report(reference, "HP2004", $"Unknown or ambiguous interface '{reference.Value}'.");

			return null;
		}
		var arguments = new List<ValueTypeSymbol>();
		foreach (var argument in reference.Children.FirstOrDefault(child => child.Kind == AstKind.GenericArguments)?.Children ?? [])
		{
			if (!TryValueType(argument, reference, out var type, scope, substitutions: substitutions))
				return null;

			arguments.Add(type);
		}

		return BindInterface(definition, arguments, reference, active ?? []);
	}

	private InterfaceSymbol? BindInterface(
		TypeDefinition definition,
		IReadOnlyList<ValueTypeSymbol> arguments,
		AstNode use,
		HashSet<string> active)
	{
		var parameters = InterfaceParameters(definition.Declaration);
		if (parameters.Count != arguments.Count)
		{
			Report(use, "HP2005", $"Interface '{definition.Declaration.Value}' has the wrong number of type arguments.");

			return null;
		}
		if (!active.Add(definition.Name))
		{
			Report(use, "HP2002", $"Interface '{definition.Declaration.Value}' has cyclic inheritance.");

			return null;
		}
		try
		{
			var substitutions = new Dictionary<string, ValueTypeSymbol>(StringComparer.Ordinal);
			for (var index = 0; index < parameters.Count; index++)
			{
				if (substitutions.TryAdd(parameters[index].Value!, arguments[index]))
					continue;

				Report(parameters[index], "HP2003", $"Duplicate generic parameter '{parameters[index].Value}'.");

				return null;
			}
			var requirements = new List<GenericTypeParameter>();
			foreach (var clause in definition.Declaration.Children.Where(child => child.Kind == AstKind.GenericConstraintClause))
			{
				var argument = substitutions[clause.Value!];
				foreach (var constraint in clause.Children)
				{
					var kind = IntrinsicConstraint(constraint.Value);
					if (kind is GenericTypeConstraint.None or GenericTypeConstraint.Class)
					{
						Unsupported(constraint, "This interface parameter constraint");

						return null;
					}
					if (argument.GenericParameter is { } parameter)
					{
						requirements.Add(parameter with { Constraints = kind, });
						argument = argument with
						{
							GenericParameter = parameter with { Constraints = parameter.Constraints | kind, },
						};
					}
					else if (MissingConstraint(argument, kind) is { } failure)
					{
						Report(use, "HP2002", $"Type '{argument.Name}' does not satisfy the {failure} interface constraint.");

						return null;
					}
				}
				substitutions[clause.Value!] = argument;
			}

			var bases = new List<InterfaceSymbol>();
			var members = new List<InterfaceMember>();
			foreach (var member in definition.Declaration.Children)
			{
				if (member.Kind is AstKind.Visibility or AstKind.GenericParameters or AstKind.GenericConstraintClause)
					continue;

				if (member.Kind == AstKind.InterfaceBases)
				{
					foreach (var reference in member.Children)
					{
						if (ResolveInterface(reference, definition.Scope, substitutions, active) is not { } basis)
							return null;

						bases.Add(basis);
						foreach (var requirement in basis.Contracts().SelectMany(binding => binding.Requirements))
						{
							foreach (var key in substitutions.Keys.ToArray())
							{
								var argument = substitutions[key];
								if (argument.GenericParameter is not { } parameter || parameter.Name != requirement.Name)
									continue;

								substitutions[key] = argument with
								{
									GenericParameter = parameter with
									{
										Constraints = parameter.Constraints | requirement.Constraints,
									},
								};
							}
						}
					}

					continue;
				}
				if (member.Kind is not (AstKind.Operator or AstKind.Function) || !HasModifier(member, "static") ||
				    !HasModifier(member, "abstract") || member.Children.Any(child => child.Kind == AstKind.Block))
				{
					Report(member, "HP2002", "An interface member must be a static abstract method or operator contract.");

					return null;
				}
				if (BindMemberContract(member, definition.Scope, substitutions) is not { } operation)
					return null;

				if (members.Any(existing => existing.Name == operation.Name &&
				                            existing.Declaration.Kind == operation.Declaration.Kind &&
				                            existing.Parameters.Count == operation.Parameters.Count))
				{
					Report(member, "HP2003", $"Duplicate member contract '{operation.Name}'.");

					return null;
				}
				members.Add(operation);
			}
			var name = arguments.Count == 0
				? definition.Name
				: $"{definition.Name}<{string.Join(",", arguments.Select(argument => argument.Name))}>";

			return new(name, bases, members, requirements);
		}
		finally
		{
			_ = active.Remove(definition.Name);
		}
	}

	private InterfaceMember? BindMemberContract(
		AstNode node,
		SourceScope? scope,
		IReadOnlyDictionary<string, ValueTypeSymbol>? substitutions)
	{
		if (node.Children.Any(child => child.Kind == AstKind.GenericParameters))
		{
			Unsupported(node, "Generic static interface members");

			return null;
		}
		if (!TryValueType(node.Children.FirstOrDefault(child => child.Kind == AstKind.Type),
			    node, out var result, scope, substitutions: substitutions))
			return null;

		var operands = new List<ParameterSymbol>();
		foreach (var parameter in node.Children.FirstOrDefault(child => child.Kind == AstKind.ParameterList)?.Children ?? [])
		{
			var access = parameter.Children.FirstOrDefault(child => child.Kind == AstKind.AccessMode);
			var type = parameter.Children.FirstOrDefault(child => child.Kind == AstKind.Type);
			if (parameter.Kind != AstKind.Parameter || type is null ||
			    parameter.Children.Count != (access is null ? 1 : 2) ||
			    access is not (null or { Value: "borrow", }))
			{
				Report(parameter, "HP2002", "Static contracts require positional value or readonly borrow parameters.");

				return null;
			}
			if (!TryValueType(type, parameter, out var operand, scope, substitutions: substitutions))
				return null;

			if (operand.IsVoid || operand.IsOwned && access is null)
			{
				Report(parameter, "HP2002", "A noncopyable contract parameter must be borrowed.");

				return null;
			}
			operands.Add(new(parameter.Value!, operand, parameter, false, null,
				access is null ? ParameterAccess.Copy : ParameterAccess.Borrow));
		}

		var arityValid = node.Value switch
		{
			"+" or "-" => operands.Count is 1 or 2,
			"!" or "~" => operands.Count == 1,
			_ => operands.Count == 2,
		};
		if (node.Kind == AstKind.Operator && (!arityValid || result.IsVoid))
		{
			Report(node, "HP2002", "An operator requires the correct number of operands and a non-void result.");

			return null;
		}

		return new(node, result, operands);
	}
}
