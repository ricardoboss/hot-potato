using HotPotato.Grammar;

namespace HotPotato.Syntax;

internal static class GenericConstraintValidator
{
	internal static void Validate(SyntaxNode root, List<SyntaxDiagnostic> diagnostics)
	{
		if (root.RuleKind is SyntaxRuleKind.FunctionDeclaration or SyntaxRuleKind.TypeDeclaration)
			ValidateDeclaration(root, diagnostics);
		foreach (var child in root.Children)
			Validate(child, diagnostics);
	}

	private static void ValidateDeclaration(SyntaxNode declaration, List<SyntaxDiagnostic> diagnostics)
	{
		var parameters = declaration.Children.FirstOrDefault(node => node.RuleKind == SyntaxRuleKind.GenericParameters);
		var names = parameters?.Children.Where(node => node.RuleKind == SyntaxRuleKind.GenericParameter)
			.Select(node =>
				node.Children.Single(child => child.Token?.Kind == SyntaxTokenKind.Identifier).Token!.Text)
			.ToHashSet(StringComparer.Ordinal) ?? [];
		HashSet<string> constrained = new(StringComparer.Ordinal);

		foreach (var clause in declaration.Children.Where(node =>
			         node.RuleKind == SyntaxRuleKind.GenericConstraintClause))
		{
			var parameter = clause.Children.Single(node => node.Token?.Kind == SyntaxTokenKind.Identifier).Token!;
			if (!names.Contains(parameter.Text))
				diagnostics.Add(new SyntaxDiagnostic("HP1006",
					$"Where clause refers to undeclared generic parameter '{parameter.Text}'.",
					parameter.Span));
			else if (!constrained.Add(parameter.Text))
				diagnostics.Add(new SyntaxDiagnostic("HP1006",
					$"Generic parameter '{parameter.Text}' already has a where clause.",
					parameter.Span));
		}
	}
}
