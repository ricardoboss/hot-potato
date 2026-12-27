namespace HotPotato.Syntax;

internal static class GenericConstraintValidator
{
    internal static void Validate(SyntaxNode root, List<SyntaxDiagnostic> diagnostics)
    {
        if (root.Kind is "functionDeclaration" or "typeDeclaration")
            ValidateDeclaration(root, diagnostics);
        foreach (var child in root.Children)
            Validate(child, diagnostics);
    }

    private static void ValidateDeclaration(SyntaxNode declaration, List<SyntaxDiagnostic> diagnostics)
    {
        var parameters = declaration.Children.FirstOrDefault(node => node.Kind == "genericParameters");
        var names = parameters?.Children.Where(node => node.Kind == "genericParameter")
            .Select(node => node.Children.Single(child => child.Kind == "Identifier").Token!.Text)
            .ToHashSet(StringComparer.Ordinal) ?? [];
        HashSet<string> constrained = new(StringComparer.Ordinal);
        foreach (var clause in declaration.Children.Where(node => node.Kind == "genericConstraintClause"))
        {
            var parameter = clause.Children.Single(node => node.Kind == "Identifier").Token!;
            if (!names.Contains(parameter.Text))
                diagnostics.Add(new SyntaxDiagnostic("HP1006", $"Where clause refers to undeclared generic parameter '{parameter.Text}'.", parameter.Span));
            else if (!constrained.Add(parameter.Text))
                diagnostics.Add(new SyntaxDiagnostic("HP1006", $"Generic parameter '{parameter.Text}' already has a where clause.", parameter.Span));
        }
    }
}