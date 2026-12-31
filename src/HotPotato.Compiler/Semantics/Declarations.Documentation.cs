using HotPotato.Syntax;
using HotPotato.Syntax.Ast;

namespace HotPotato.Compiler.Semantics;

internal sealed partial class Declarations
{
	internal SourceSpan? ResolveDocumentationReference(string name, SourceScope scope, AstNode? owner,
		AstNode? callable)
	{
		if (!name.Contains('.'))
		{
			foreach (var declaration in new[] { callable, owner, })
			{
				if (declaration is null)
					continue;

				var parameters = DocumentationParameters(declaration).Where(node => node.Value == name).ToArray();
				if (parameters.Length > 0)
					return parameters is [var parameter] ? parameter.Span : null;
			}

			if (owner is not null &&
			    editorTypes.FirstOrDefault(type => type.Declaration == owner) is { } enclosing)
			{
				var members = DocumentationMembers(enclosing, name, scope, owner);
				if (members.Length > 0)
					return members is [var member] ? member.Span : null;
			}
		}

		var types = editorTypes.Select(type => (type.Declaration, type.Scope));
		var functions = Functions.Values
			.Where(symbol => symbol.Component is null && symbol.ConfigurationConstructor is null)
			.Select(symbol => (symbol.Declaration, symbol.Scope));
		var globals = Globals.Values.Select(symbol => (symbol.Declaration, symbol.Scope));
		(AstNode Declaration, SourceScope? Scope)[] declarations = [.. types, .. functions, .. globals];
		var symbols = Find(declarations, name, scope, symbol => symbol);
		if (symbols.Length == 0 && name.Contains('.'))
		{
			symbols = Find(declarations, $"{scope.Source.Namespace}.{name}", scope, symbol => symbol);
			if (symbols.Length == 0)
				symbols = [.. scope.Imports.Distinct(StringComparer.Ordinal)
					.SelectMany(import => Find(declarations, $"{import}.{name}", scope, symbol => symbol))
					.Distinct(),
				];
		}
		if (symbols.Length > 0)
			return symbols is [var symbol] ? symbol.Declaration.Span : null;

		var dot = name.LastIndexOf('.');
		if (dot < 0)
		{
			if (FindValueTypes(name, scope) is [var valueType])
				return valueType.Declaration.Span;

			if (name == "List" && IsListType(new(AstKind.Type, default, name, []), scope))
				return editorTypes.SingleOrDefault(type => type.Scope?.Source.Package == "$sdk" &&
					type.Declaration.Value == "List")?.Declaration.Span;

			return null;
		}

		var typeName = name[..dot];
		var memberName = name[(dot + 1)..];
		var matchingTypes = Find(editorTypes, typeName, scope, DescribeType);
		if (matchingTypes.Length == 0 && typeName.Contains('.'))
		{
			matchingTypes = Find(editorTypes, $"{scope.Source.Namespace}.{typeName}", scope, DescribeType);
			if (matchingTypes.Length == 0)
				matchingTypes = [.. scope.Imports.Distinct(StringComparer.Ordinal)
					.SelectMany(import => Find(editorTypes, $"{import}.{typeName}", scope, DescribeType))
					.Distinct()];
		}
		if (matchingTypes.Length == 0)
			matchingTypes = FindValueTypes(typeName, scope);

		if (matchingTypes is not [var matched])
			return null;

		var matchingMembers = DocumentationMembers(matched, memberName, scope, owner);
		if (matchingMembers.Length > 0)
			return matchingMembers is [var memberDeclaration] ? memberDeclaration.Span : null;

		if (matched.Scope is { } typeScope &&
		    FindFunctions($"{Qualified(matched.Declaration, typeScope)}.{memberName}", scope) is [var function])
			return function.Declaration.Span;

		return null;
	}

	private static IEnumerable<AstNode> DocumentationParameters(AstNode declaration)
	{
		foreach (var child in declaration.Children)
		{
			if (child.Kind is AstKind.Parameter or AstKind.GenericParameter)
				yield return child;

			if (child.Kind is not (AstKind.ParameterList or AstKind.NamedParameters or AstKind.GenericParameters))
				continue;

			foreach (var parameter in DocumentationParameters(child))
				yield return parameter;
		}
	}

	private AstNode[] DocumentationMembers(TypeDefinition type, string name, SourceScope scope, AstNode? owner)
	{
		var visited = new HashSet<AstNode>();
		var current = type;
		while (visited.Add(current.Declaration))
		{
			var members = current.Declaration.Children.SelectMany(child =>
					child.Kind == AstKind.EnumCaseList ? child.Children : new[] { child })
				.Where(child => child.Value == name &&
				                child.Kind is AstKind.Function or AstKind.Field or AstKind.Property or
				                AstKind.Event or AstKind.Case && DocumentationMemberVisible(child, current, scope, owner))
				.ToArray();
			if (members.Length > 0)
				return members;

			if (current.Declaration.Children.FirstOrDefault(child => child.Kind == AstKind.BaseClass)
			    is not { Value: { } baseName, } || FindClasses(baseName, current.Scope) is not [var parent])
				break;

			current = parent;
		}

		return [];
	}

	private bool DocumentationMemberVisible(AstNode member, TypeDefinition declaringType, SourceScope scope,
		AstNode? owner)
	{
		if (member.Kind == AstKind.Case || owner == declaringType.Declaration)
			return true;

		if (Visibility(member) == "public")
			return true;

		if (Visibility(member) == "internal")
			return declaringType.Scope?.Source.Package == scope.Source.Package;

		if (Visibility(member) != "protected" || owner is null ||
		    editorTypes.FirstOrDefault(type => type.Declaration == owner) is not { } current)
			return false;

		var visited = new HashSet<AstNode>();
		while (visited.Add(current.Declaration))
		{
			if (current.Declaration == declaringType.Declaration)
				return true;

			if (current.Declaration.Children.FirstOrDefault(child => child.Kind == AstKind.BaseClass)
			    is not { Value: { } baseName, } || FindClasses(baseName, current.Scope) is not [var parent])
				break;

			current = parent;
		}

		return false;
	}
}
