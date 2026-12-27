using HotPotato.Compiler.Types;
using HotPotato.Syntax;
using HotPotato.Syntax.Ast;

namespace HotPotato.Compiler.Semantics;

internal sealed class Declarations(List<SyntaxDiagnostic> diagnostics)
{
    public Dictionary<string, FunctionSymbol> Functions { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, GlobalSymbol> Globals { get; } = new(StringComparer.Ordinal);

    public void Collect(AstNode root)
    {
        foreach (var node in root.Children)
        {
            switch (node.Kind)
            {
                case "function": CollectFunction(node); break;
                case "constant": CollectGlobal(node); break;
                default: Unsupported(node, $"Top-level declaration '{node.Kind}'"); break;
            }
        }
    }

    private void CollectFunction(AstNode node)
    {
        if (node.Children.Any(n => n.Kind is "genericParameters" or "genericConstraintClause" or "accessMode"))
        {
            Unsupported(node, "Generic functions and ownership-qualified returns");
            return;
        }

        if (!TryType(node.Children.FirstOrDefault(n => n.Kind == "type"), out var returnType))
            return;

        var parameters = new List<ParameterSymbol>();
        var parameterList = node.Children.FirstOrDefault(n => n.Kind == "parameterList");
        foreach (var parameter in parameterList?.Children ?? [])
        {
            if (parameter.Kind != "parameter" || parameter.Children.Count != 1)
            {
                Unsupported(parameter, "Named, optional or ownership-qualified parameters");
                return;
            }

            if (!TryType(parameter.Children[0], out var type) || type == PrimitiveType.Void)
            {
                if (type == PrimitiveType.Void)
                    Report(parameter, "HP2002", "A parameter cannot have type void.");
                return;
            }

            if (parameters.Any(p => p.Name == parameter.Value))
            {
                Report(parameter, "HP2003", $"Duplicate parameter '{parameter.Value}'.");
                return;
            }
            parameters.Add(new ParameterSymbol(parameter.Value!, type, parameter));
        }

        var name = node.Value!;
        if (Functions.ContainsKey(name))
        {
            Unsupported(node, "Function overloads");
            return;
        }
        if (Globals.ContainsKey(name))
        {
            Report(node, "HP2003", $"Duplicate declaration '{name}'.");
            return;
        }

        foreach (var attribute in node.Children.Where(n => n.Kind == "attributes").SelectMany(n => n.Children))
            if (attribute.Value is not ("Pure" or "NoAlloc" or "NonBlocking" or "ReadOnly"))
            {
                Unsupported(attribute, $"Attribute '{attribute.Value}'");
                return;
            }

        Functions.Add(name, new FunctionSymbol(name, returnType, parameters, node, node.Children.Single(n => n.Kind == "block")));
    }

    private void CollectGlobal(AstNode node)
    {
        var typeNode = node.Children.FirstOrDefault(n => n.Kind == "type");
        if (!TryType(typeNode, out var type))
            return;
        if (type == PrimitiveType.Void)
        {
            Report(node, "HP2002", "A constant cannot have type void.");
            return;
        }

        if (node.Children.Any(n => n.Kind == "attributes"))
        {
            Unsupported(node, "Attributes on constants");
            return;
        }

        if (Functions.ContainsKey(node.Value!) || Globals.ContainsKey(node.Value!))
        {
            Report(node, "HP2003", $"Duplicate declaration '{node.Value}'.");
            return;
        }
        Globals.Add(node.Value!, new GlobalSymbol(node.Value!, type, node, node.Children[^1]));
    }

    private bool TryType(AstNode? node, out PrimitiveType type)
    {
        if (node is { Kind: "type", Children.Count: 0 } && PrimitiveTypes.TryParse(node.Value, out type))
            return true;
        type = default;
        if (node is not null)
            Unsupported(node, $"Type '{node.Value ?? node.Kind}'");
        else
            diagnostics.Add(new SyntaxDiagnostic("HP2001", "This type is not implemented by the initial compiler.", default));
        return false;
    }

    private void Unsupported(AstNode node, string feature) =>
        Report(node, "HP2001", $"{feature} is not implemented by the initial compiler.");

    private void Report(AstNode node, string code, string message) =>
        diagnostics.Add(new SyntaxDiagnostic(code, message, node.Span));
}
