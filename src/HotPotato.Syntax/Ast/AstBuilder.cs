namespace HotPotato.Syntax.Ast;

/// <summary>Lower the successful concrete syntax tree into a compact, compiler-owned AST.</summary>
public static partial class AstBuilder
{
	public static AstNode? Build(ParseResult result) => result.Succeeded ? Lower(result.Root) : null;

	private static AstNode Lower(SyntaxNode node) => node.Kind switch
	{
		"compilationUnit" => Make(node, AstKind.Program, children: Rules(node).Select(Lower)),
		"topLevelDeclaration" or "memberDeclaration" => Declaration(node),
		"functionDeclaration" or "constructorDeclaration" or "constantDeclaration" or "propertyDeclaration" or "fieldDeclaration" or "typeDeclaration" or "enumCase" or "accessor" => Declared(node),
		"importDeclaration" => Make(node, AstKind.Import, Text(Rules(node).Single())),
		"typeRef" => Lower(Rules(node).Single()),
		"ordinaryType" => Type(node),
		"callableType" => CallableType(node),
		"callableParameterList" or "callableParameter" => Make(node, WrapperKind(node.Kind), children: Rules(node).Select(Lower)),
		"numericType" or "integerType" or "typeConstraint" or "accessMode" or "visibility" => Make(node, WrapperKind(node.Kind), Text(node)),
		"qualifiedName" => Make(node, AstKind.Name, Text(node)),
		"parameter" or "lambdaParameter" or "genericParameter" or "genericConstraintClause" => Parameter(node),
		"localDeclaration" => Local(node),
		"statement" => Statement(node),
		"block" => Make(node, AstKind.Block, children: Rules(node).Select(Lower)),
		"simpleStatement" or "expression" => Lower(Rules(node).Single()),
		"forInitializer" or "forCondition" or "forUpdate" => Make(node, WrapperKind(node.Kind), children: Rules(node).Select(Lower)),
		"genericArgument" => Rules(node).SingleOrDefault() is { } argument ? Lower(argument) : Make(node, AstKind.Literal, FirstToken(node)),
		"assignmentStatement" => Assignment(node),
		"incrementStatement" => Make(node, AstKind.Increment, FirstToken(node), Rules(node).Select(Lower)),
		"conditionalExpression" => Conditional(node),
		"logicalOrExpression" or "logicalAndExpression" or "bitwiseOrExpression" or "bitwiseXorExpression" or "bitwiseAndExpression" or
		"equalityExpression" or "comparisonExpression" or "shiftExpression" or "additiveExpression" or "multiplicativeExpression" => Binary(node),
		"unaryExpression" => Unary(node),
		"postfixExpression" => Postfix(node),
		"primaryExpression" => Primary(node),
		"typedNumericLiteral" => Make(node, AstKind.Literal, TokenText(node, "Number"), Rules(node).Select(Lower)),
		"lambdaExpression" => Make(node, AstKind.Lambda, children: Rules(node).Select(Lower)),
		"matchExpression" => Make(node, AstKind.Match, children: Rules(node).Select(Lower)),
		"matchArm" => MatchArm(node),
		"pattern" => Pattern(node),
		"argument" => Make(node, AstKind.Argument, TokenText(node, "Identifier"), Rules(node).Select(Lower)),
		"initializer" => Make(node, AstKind.Initializer, TokenText(node, "Identifier"), Rules(node).Select(Lower)),
		"attributeList" => Make(node, AstKind.Attributes, children: Rules(node).Select(Lower)),
		"enumCaseList" or "genericParameters" or "genericArguments" or "parameterList" or "namedParameters" or "lambdaParameters" or
		"argumentList" or "objectInitializer" => Make(node, WrapperKind(node.Kind), children: Rules(node).Select(Lower)),
		_ when node.Token is not null => Make(node, AstKind.Token, node.Token.Text),
		_ => throw new InvalidOperationException($"No AST lowering for {node.Kind}"),
	};

	private static IEnumerable<SyntaxNode> Rules(SyntaxNode node) => node.Children.Where(child => child.Token is null);

	private static IEnumerable<SyntaxNode> Tokens(SyntaxNode node) => node.Children.Where(child => child.Token is not null);

	private static string? TokenText(SyntaxNode node, string kind) => Tokens(node).FirstOrDefault(token => token.Kind == kind)?.Token?.Text;

	private static string? FirstToken(SyntaxNode node) => Tokens(node).FirstOrDefault()?.Token?.Text;

	private static string Text(SyntaxNode node) => node.Token?.Text ?? string.Concat(node.Children.Select(Text));

	private static bool Has(SyntaxNode node, string text) => Tokens(node).Any(token => token.Token?.Text == text);

	private static SourceSpan Cover(SourceSpan start, SourceSpan end) =>
		start with
		{
			Length = end.Start + end.Length - start.Start,
		};

	private static AstNode Make(SyntaxNode source, AstKind kind, string? value = null, IEnumerable<AstNode>? children = null) =>
		new(kind, source.Span, value, children is null ? [] : [.. children,]);

	private static AstKind WrapperKind(string kind) => kind switch
	{
		"callableParameterList" => AstKind.CallableParameterList,
		"callableParameter" => AstKind.CallableParameter,
		"numericType" => AstKind.NumericType,
		"integerType" => AstKind.IntegerType,
		"typeConstraint" => AstKind.TypeConstraint,
		"accessMode" => AstKind.AccessMode,
		"visibility" => AstKind.Visibility,
		"parameter" => AstKind.Parameter,
		"lambdaParameter" => AstKind.LambdaParameter,
		"genericParameter" => AstKind.GenericParameter,
		"genericConstraintClause" => AstKind.GenericConstraintClause,
		"forInitializer" => AstKind.ForInitializer,
		"forCondition" => AstKind.ForCondition,
		"forUpdate" => AstKind.ForUpdate,
		"enumCaseList" => AstKind.EnumCaseList,
		"genericParameters" => AstKind.GenericParameters,
		"genericArguments" => AstKind.GenericArguments,
		"parameterList" => AstKind.ParameterList,
		"namedParameters" => AstKind.NamedParameters,
		"lambdaParameters" => AstKind.LambdaParameters,
		"argumentList" => AstKind.ArgumentList,
		"objectInitializer" => AstKind.ObjectInitializer,
		"if" => AstKind.If,
		"while" => AstKind.While,
		"for" => AstKind.For,
		"return" => AstKind.Return,
		"break" => AstKind.Break,
		"continue" => AstKind.Continue,
		"keep" => AstKind.Keep,
		"interpolationVariable" => AstKind.InterpolationVariable,
		"interpolationText" => AstKind.InterpolationText,
		_ => throw new InvalidOperationException($"No AST kind for {kind}"),
	};
}
