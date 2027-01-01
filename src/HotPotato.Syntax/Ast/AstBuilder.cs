using HotPotato.Grammar;

namespace HotPotato.Syntax.Ast;

/// <summary>Lower the successful concrete syntax tree into a compact, compiler-owned AST.</summary>
public sealed partial class AstBuilder
{
	private readonly bool recovering;

	private AstBuilder(bool recovering = false) => this.recovering = recovering;

	public static AstNode? Build(ParseResult result) => result.Succeeded ? new AstBuilder().Lower(result.Root) : null;

	/// <summary>Retain successfully parsed fragments for editor analysis without accepting them for compilation.</summary>
	public static AstNode BuildRecovered(ParseResult result) => new AstBuilder(recovering: true).Lower(result.Root);

	private AstNode Lower(SyntaxNode node)
	{
		if (!recovering)
			return LowerCore(node);

		try
		{
			return LowerCore(node);
		}
		catch (Exception exception) when (exception is InvalidOperationException or ArgumentOutOfRangeException
			                                  or IndexOutOfRangeException)
		{
			return Make(node, AstKind.Invalid, children: Rules(node).Select(Lower));
		}
	}

	private AstNode TypeConstraint(SyntaxNode node)
	{
		var rules = Rules(node).ToArray();

		return rules.Length == 0
			? Make(node, AstKind.TypeConstraint, Text(node))
			: Make(node, AstKind.TypeConstraint, Text(rules[0]), rules.Skip(1).Select(Lower));
	}

	private AstNode LowerCore(SyntaxNode node) => node.RuleKind switch
	{
		SyntaxRuleKind.CompilationUnit => Children(node, AstKind.Program),
		SyntaxRuleKind.TopLevelDeclaration or SyntaxRuleKind.MemberDeclaration => Declaration(node),
		SyntaxRuleKind.TypeDeclaration when FirstTokenKind(node) == SyntaxTokenKind.KeywordExternal => PrimitiveDeclaration(node),
		SyntaxRuleKind.TypeDeclaration => Declared(node,
			(Has(node, SyntaxTokenKind.KeywordAbstract) ? SyntaxTokenKind.KeywordClass : FirstTokenKind(node)) switch
			{
				SyntaxTokenKind.KeywordClass => AstKind.Class,
				SyntaxTokenKind.KeywordStruct => AstKind.Struct,
				SyntaxTokenKind.KeywordEnum => AstKind.Enum,
				SyntaxTokenKind.KeywordInterface => AstKind.Interface,
				_ => throw new InvalidOperationException("Unknown type declaration."),
			}),
		SyntaxRuleKind.BaseClass => Make(node,
			AstKind.BaseClass,
			Text(Rules(node).First()),
			Rules(node).Skip(1).Select(Lower)),
		SyntaxRuleKind.InterfaceBases => Children(node, AstKind.InterfaceBases),
		SyntaxRuleKind.InterfaceReference => Make(node,
			AstKind.InterfaceReference,
			Text(Rules(node).First()),
			Rules(node).Skip(1).Select(Lower)),
		SyntaxRuleKind.OperatorDeclaration => Operator(node),
		SyntaxRuleKind.FunctionDeclaration => Declared(node, AstKind.Function),
		SyntaxRuleKind.ConstructorDeclaration => Declared(node, AstKind.Constructor),
		SyntaxRuleKind.ConstantDeclaration => Declared(node, AstKind.Constant),
		SyntaxRuleKind.PropertyDeclaration => Declared(node, AstKind.Property),
		SyntaxRuleKind.EventDeclaration => Declared(node, AstKind.Event),
		SyntaxRuleKind.GenericTypeReceiver => GenericTypeReceiver(node),
		SyntaxRuleKind.FieldDeclaration => Declared(node, AstKind.Field),
		SyntaxRuleKind.EnumCase => Declared(node, AstKind.Case),
		SyntaxRuleKind.Accessor => Declared(node, AstKind.Accessor),
		SyntaxRuleKind.ImportDeclaration => Make(node, AstKind.Import, Text(Rules(node).Single())),
		SyntaxRuleKind.TypeRef => Lower(Rules(node).Single()),
		SyntaxRuleKind.OrdinaryType => Type(node),
		SyntaxRuleKind.CallableType => CallableType(node),
		SyntaxRuleKind.CallableParameterList => Children(node, AstKind.CallableParameterList),
		SyntaxRuleKind.CallableParameter => Children(node, AstKind.CallableParameter),
		SyntaxRuleKind.ForInitializer => Children(node, AstKind.ForInitializer),
		SyntaxRuleKind.ForCondition => Children(node, AstKind.ForCondition),
		SyntaxRuleKind.ForUpdate => Children(node, AstKind.ForUpdate),
		SyntaxRuleKind.EnumCaseList => Children(node, AstKind.EnumCaseList),
		SyntaxRuleKind.GenericParameters => Children(node, AstKind.GenericParameters),
		SyntaxRuleKind.GenericArguments => Children(node, AstKind.GenericArguments),
		SyntaxRuleKind.ParameterList => Children(node, AstKind.ParameterList),
		SyntaxRuleKind.NamedParameters => Children(node, AstKind.NamedParameters),
		SyntaxRuleKind.LambdaParameters => Children(node, AstKind.LambdaParameters),
		SyntaxRuleKind.ArgumentList => Children(node, AstKind.ArgumentList),
		SyntaxRuleKind.ObjectInitializer => Children(node, AstKind.ObjectInitializer),
		SyntaxRuleKind.NumericType => Make(node, AstKind.NumericType, Text(node)),
		SyntaxRuleKind.IntegerType => Make(node, AstKind.IntegerType, Text(node)),
		SyntaxRuleKind.TypeConstraint => TypeConstraint(node),
		SyntaxRuleKind.AccessMode => Make(node, AstKind.AccessMode, Text(node)),
		SyntaxRuleKind.Visibility => Make(node, AstKind.Visibility, Text(node)),
		SyntaxRuleKind.QualifiedName => Make(node, AstKind.Name, Text(node)),
		SyntaxRuleKind.Parameter => Parameter(node, AstKind.Parameter),
		SyntaxRuleKind.LambdaParameter => Parameter(node, AstKind.LambdaParameter),
		SyntaxRuleKind.GenericParameter => Parameter(node, AstKind.GenericParameter),
		SyntaxRuleKind.GenericConstraintClause => Parameter(node, AstKind.GenericConstraintClause),
		SyntaxRuleKind.LocalDeclaration => Local(node),
		SyntaxRuleKind.Statement => Statement(node),
		SyntaxRuleKind.Block => Children(node, AstKind.Block),
		SyntaxRuleKind.SimpleStatement or SyntaxRuleKind.Expression => Lower(Rules(node).Single()),
		SyntaxRuleKind.GenericArgument => Rules(node).SingleOrDefault() is { } argument
			? Lower(argument)
			: Make(node, AstKind.Literal, FirstToken(node)),
		SyntaxRuleKind.AssignmentStatement => Assignment(node),
		SyntaxRuleKind.IncrementStatement => Make(node, AstKind.Increment, FirstToken(node), Rules(node).Select(Lower)),
		SyntaxRuleKind.ConditionalExpression => Conditional(node),
		SyntaxRuleKind.LogicalOrExpression or SyntaxRuleKind.LogicalAndExpression or SyntaxRuleKind.BitwiseOrExpression
			or SyntaxRuleKind.BitwiseXorExpression or SyntaxRuleKind.BitwiseAndExpression or
			SyntaxRuleKind.EqualityExpression or SyntaxRuleKind.ComparisonExpression or SyntaxRuleKind.ShiftExpression
			or SyntaxRuleKind.AdditiveExpression or SyntaxRuleKind.MultiplicativeExpression => Binary(node),
		SyntaxRuleKind.UnaryExpression => Unary(node),
		SyntaxRuleKind.PostfixExpression => Postfix(node),
		SyntaxRuleKind.PrimaryExpression => Primary(node),
		SyntaxRuleKind.TypedNumericLiteral => Make(node,
			AstKind.Literal,
			TokenText(node, SyntaxTokenKind.Number),
			Rules(node).Select(Lower)),
		SyntaxRuleKind.LambdaExpression => Children(node, AstKind.Lambda),
		SyntaxRuleKind.MatchExpression => Children(node, AstKind.Match),
		SyntaxRuleKind.MatchArm or SyntaxRuleKind.DoMatchArm => MatchArm(node),
		SyntaxRuleKind.MatchBody => MatchBody(node),
		SyntaxRuleKind.DoMatchExpression => Children(node, AstKind.DoMatch),
		SyntaxRuleKind.DoErrorPattern => DoErrorPattern(node),
		SyntaxRuleKind.IfExpression => Children(node, AstKind.IfExpression),
		SyntaxRuleKind.Pattern => Pattern(node),
		SyntaxRuleKind.Argument => Make(node,
			AstKind.Argument,
			TokenText(node, SyntaxTokenKind.Identifier),
			Rules(node).Select(Lower)),
		SyntaxRuleKind.Initializer => Make(node,
			AstKind.Initializer,
			TokenText(node, SyntaxTokenKind.Identifier),
			Rules(node).Select(Lower)),
		SyntaxRuleKind.AttributeList => Children(node, AstKind.Attributes),
		_ when node.Token is not null => Make(node, AstKind.Token, node.Token.Text),
		_ => throw new InvalidOperationException($"No AST lowering for {node.RuleKind}"),
	};

	private IEnumerable<SyntaxNode> Rules(SyntaxNode node) =>
		node.Children.Where(child => child.RuleKind is not null);

	private IEnumerable<SyntaxNode> Tokens(SyntaxNode node) =>
		node.Children.Where(child => child.Token is not null && (!recovering || !child.IsError));

	private string? TokenText(SyntaxNode node, SyntaxTokenKind kind) =>
		Tokens(node).FirstOrDefault(token => token.Token?.Kind == kind)?.Token?.Text;

	private string? FirstToken(SyntaxNode node) => Tokens(node).FirstOrDefault()?.Token?.Text;

	private SyntaxTokenKind? FirstTokenKind(SyntaxNode node) => Tokens(node).FirstOrDefault()?.Token?.Kind;

	private string Text(SyntaxNode node) => node.Token?.Text ?? string.Concat(node.Children.Select(Text));

	private bool Has(SyntaxNode node, string text) => Tokens(node).Any(token => token.Token?.Text == text);

	private bool Has(SyntaxNode node, SyntaxTokenKind kind) =>
		Tokens(node).Any(token => token.Token?.Kind == kind);

	private SourceSpan Cover(SourceSpan start, SourceSpan end) =>
		start with
		{
			Length = end.Start + end.Length - start.Start,
		};

	private AstNode Children(SyntaxNode node, AstKind kind) =>
		Make(node, kind, children: Rules(node).Select(Lower));

	private AstNode Make(SyntaxNode source,
		AstKind kind,
		string? value = null,
		IEnumerable<AstNode>? children = null) =>
		new(kind, source.Span, value, children is null ? [] : [.. children]);
}
