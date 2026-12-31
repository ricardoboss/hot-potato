using HotPotato.Syntax.Ast;

namespace HotPotato.Compiler.Semantics;

internal sealed partial class FunctionLowerer
{
	internal EditorDefinition? ResolveEditorReference(
		AstNode node,
		bool callee,
		AstNode? call,
		AstNode? construction,
		AstNode? match,
		AstNode? arm,
		int offset)
	{
		try
		{
			PrepareEditorScope(offset);
			if (node.Kind == AstKind.Argument && call is not null && ResolveFunction(call.Children[0]) is { } called)
			{
				var parameter = called.Parameters.SingleOrDefault(parameter => parameter.Named &&
					parameter.Name == node.Value);

				return parameter is null ? null : Declarations.EditorDefinition(parameter.Declaration, called.Scope);
			}

			if (node.Kind == AstKind.Initializer && construction is not null)
			{
				if (declarations.FindComponents(construction.Children[0].Value!, function.Scope) is [var component] &&
				    component.Configuration.TryGetValue(node.Value!, out var property))
					return Declarations.EditorDefinition(property.Declaration, component.Scope);

				return TypeOf(construction.Children[0]).Structure is { } structure &&
				       structure.Fields.TryGetValue(node.Value!, out var initialized) &&
				       initialized.Accessible(function.Scope?.Source.Package)
					? declarations.EditorValueMemberDefinition(structure.Name, initialized.Name)
					: null;
			}

			if (node.Kind == AstKind.Pattern && match is not null)
			{
				var subject = match.Children[0];
				if (subject is { Kind: AstKind.Unary, Value: "move", Children: [var operand] })
					subject = operand;

				if (NaturalType(subject)?.Enumeration is { } enumeration &&
				    enumeration.Cases.ContainsKey(node.Value!))
					return declarations.EditorValueMemberDefinition(enumeration.Name, node.Value!);

				return null;
			}

			if (EnumMember(node) is { } member)
				return declarations.EditorValueMemberDefinition(member.Type.Name, member.Case.Name);

			if (callee)
				return ResolveFunction(node) is { } target
					? Declarations.EditorDefinition(target.Declaration, target.Scope)
					: null;

			if (node.Kind == AstKind.MemberAccess)
			{
				if (NaturalType(node.Children[0])?.Structure is { } structure &&
				    structure.Fields.TryGetValue(node.Value!, out var fieldSymbol) &&
				    fieldSymbol.Accessible(function.Scope?.Source.Package))
					return declarations.EditorValueMemberDefinition(structure.Name, fieldSymbol.Name);

				var candidates = CompleteMembers(node.Children[0]).Where(candidate => candidate.Name == node.Value)
					.Select(candidate => candidate.Definition).OfType<EditorDefinition>()
					.DistinctBy(d => d.Span).ToArray();
				if (candidates is [var definition])
					return definition;

				if (candidates.Length > 1)
					return null;

				if (QualifiedName(node) is { } qualified)
					return declarations.QualifiedCompletions(qualified, function.Scope!).SingleOrDefault()?.Definition;

				return null;
			}

			if (arm?.Children[0].Children.FirstOrDefault(pattern =>
				    pattern is { Kind: AstKind.Pattern, Children.Count: 0, } &&
				    pattern.Value == node.Value) is { } payload)
				return Declarations.EditorDefinition(payload, function.Scope);

			if (Find(node.Value) is { } binding)
				return Declarations.EditorDefinition(binding.Declaration, function.Scope);

			if (FindField(node.Value) is { } field)
				return Declarations.EditorDefinition(field.Declaration, function.Component?.StateScope);

			if (ResolveGlobal(node) is { } global)
				return Declarations.EditorDefinition(global.Declaration, global.Scope);

			if (ResolveFunction(node) is { } referenced)
				return Declarations.EditorDefinition(referenced.Declaration, referenced.Scope);

			return declarations.EditorTypeDefinition(node.Value!, function.Scope);
		}
		catch (LoweringException)
		{
			return null;
		}
	}
}
