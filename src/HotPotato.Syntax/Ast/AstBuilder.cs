namespace HotPotato.Syntax.Ast;

/// <summary>Lower the successful concrete syntax tree into a compact, compiler-owned AST.</summary>
public static partial class AstBuilder
{
    public static AstNode? Build(ParseResult result) => result.Succeeded ? Lower(result.Root) : null;

    private static AstNode Lower(SyntaxNode node) => node.Kind switch
    {
        "compilationUnit" => Make(node, "program", children: Rules(node).Select(Lower)),
        "topLevelDeclaration" or "memberDeclaration" => Declaration(node),
        "functionDeclaration" or "constructorDeclaration" or "constantDeclaration" or "propertyDeclaration" or "fieldDeclaration" or "typeDeclaration" or "enumCase" or "accessor" => Declared(node),
        "importDeclaration" => Make(node, "import", Text(Rules(node).Single())),
        "typeRef" => Lower(Rules(node).Single()),
        "ordinaryType" => Type(node),
        "callableType" => CallableType(node),
        "callableParameterList" or "callableParameter" => Make(node, node.Kind, children: Rules(node).Select(Lower)),
        "numericType" or "integerType" or "typeConstraint" or "accessMode" or "visibility" => Make(node, node.Kind, Text(node)),
        "qualifiedName" => Make(node, "name", Text(node)),
        "parameter" or "lambdaParameter" or "genericParameter" or "genericConstraintClause" => Parameter(node),
        "localDeclaration" => Local(node),
        "statement" => Statement(node),
        "block" => Make(node, "block", children: Rules(node).Select(Lower)),
        "simpleStatement" or "expression" => Lower(Rules(node).Single()),
        "forInitializer" or "forCondition" or "forUpdate" => Make(node, node.Kind, children: Rules(node).Select(Lower)),
        "genericArgument" => Rules(node).SingleOrDefault() is { } argument ? Lower(argument) : Make(node, "literal", FirstToken(node)),
        "assignmentStatement" => Assignment(node),
        "incrementStatement" => Make(node, "increment", FirstToken(node), Rules(node).Select(Lower)),
        "conditionalExpression" => Conditional(node),
        "logicalOrExpression" or "logicalAndExpression" or "bitwiseOrExpression" or "bitwiseXorExpression" or "bitwiseAndExpression" or
        "equalityExpression" or "comparisonExpression" or "shiftExpression" or "additiveExpression" or "multiplicativeExpression" => Binary(node),
        "unaryExpression" => Unary(node),
        "postfixExpression" => Postfix(node),
        "primaryExpression" => Primary(node),
        "typedNumericLiteral" => Make(node, "literal", TokenText(node, "Number"), Rules(node).Select(Lower)),
        "lambdaExpression" => Make(node, "lambda", children: Rules(node).Select(Lower)),
        "matchExpression" => Make(node, "match", children: Rules(node).Select(Lower)),
        "matchArm" => MatchArm(node),
        "pattern" => Pattern(node),
        "argument" => Make(node, "argument", TokenText(node, "Identifier"), Rules(node).Select(Lower)),
        "initializer" => Make(node, "initializer", TokenText(node, "Identifier"), Rules(node).Select(Lower)),
        "attributeList" => Make(node, "attributes", children: Rules(node).Select(Lower)),
        "enumCaseList" or "genericParameters" or "genericArguments" or "parameterList" or "namedParameters" or "lambdaParameters" or
        "argumentList" or "objectInitializer" => Make(node, node.Kind, children: Rules(node).Select(Lower)),
        _ when node.Token is not null => Make(node, "token", node.Token.Text),
        _ => throw new InvalidOperationException($"No AST lowering for {node.Kind}")
    };

    private static IEnumerable<SyntaxNode> Rules(SyntaxNode node) => node.Children.Where(child => child.Token is null);
    private static IEnumerable<SyntaxNode> Tokens(SyntaxNode node) => node.Children.Where(child => child.Token is not null);
    private static string? TokenText(SyntaxNode node, string kind) => Tokens(node).FirstOrDefault(token => token.Kind == kind)?.Token?.Text;
    private static string? FirstToken(SyntaxNode node) => Tokens(node).FirstOrDefault()?.Token?.Text;
    private static string Text(SyntaxNode node) => node.Token?.Text ?? string.Concat(node.Children.Select(Text));
    private static bool Has(SyntaxNode node, string text) => Tokens(node).Any(token => token.Token?.Text == text);

    private static SourceSpan Cover(SourceSpan start, SourceSpan end) =>
        start with { Length = end.Start + end.Length - start.Start };

    private static AstNode Make(SyntaxNode source, string kind, string? value = null, IEnumerable<AstNode>? children = null) =>
        new(kind, source.Span, value, children?.ToArray() ?? []);
}
