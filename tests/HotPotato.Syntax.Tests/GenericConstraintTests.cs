using HotPotato.Syntax.Ast;
using NUnit.Framework;

namespace HotPotato.Syntax.Tests;

public sealed class GenericConstraintTests
{
    [Test]
    public void MultipleConstraintsAndValueParametersLowerSeparately()
    {
        const string source = "struct Buffer<T, N, U> where T: struct, defaultable, where N: const u32 where U: class { T[N] Data; }";
        var parsed = new HotPotatoParserService().Parse(source);
        Assert.That(parsed.Diagnostics, Is.Empty, string.Join(Environment.NewLine, parsed.Diagnostics));
        var declaration = AstBuilder.Build(parsed)!.Children.Single();
        var clauses = declaration.Children.Where(node => node.Kind == "genericConstraintClause").ToArray();
        Assert.That(clauses.Select(clause => clause.Value), Is.EqualTo(new[] { "T", "N", "U" }));
        Assert.That(clauses[0].Children.Select(constraint => constraint.Value), Is.EqualTo(new[] { "struct", "defaultable" }));
        Assert.That(clauses[1].Children.Select(constraint => constraint.Value), Is.EqualTo(new[] { "const", "u32" }));
        Assert.That(clauses[2].Children.Single().Value, Is.EqualTo("class"));
    }

    [Test]
    public void FunctionConstraintFollowsSignature()
    {
        var result = new HotPotatoParserService().Parse("T F<T>(T value) where T: copyable, defaultable { return value; }");
        Assert.That(result.Succeeded, Is.True);
        Assert.That(AstBuilder.Build(result)!.Children.Single().Children.Single(node => node.Kind == "genericConstraintClause").Value, Is.EqualTo("T"));
    }

    [TestCase("struct F<T: copyable> { }")]
    [TestCase("void F<T>() where T: { }")]
    [TestCase("void F<T, U>() where T: const u32, copyable { }")]
    public void RejectsMalformedOrSupersededConstraintSyntax(string text) =>
        Assert.That(new HotPotatoParserService().Parse(text).Succeeded, Is.False);

    [TestCase("void F<T>() where U: class { }", "Where clause refers to undeclared generic parameter 'U'.")]
    [TestCase("void F<T>() where T: class where T: copyable { }", "Generic parameter 'T' already has a where clause.")]
    [TestCase("void F() where T: class { }", "Where clause refers to undeclared generic parameter 'T'.")]
    public void ReportsInvalidWhereClauseParameters(string text, string message)
    {
        var diagnostic = new HotPotatoParserService().Parse(text).Diagnostics.Single();
        Assert.That(diagnostic.Code, Is.EqualTo("HP1006"));
        Assert.That(diagnostic.Message, Is.EqualTo(message));
    }

    [Test]
    public void RejectsFloatingPointConstantParameter() =>
        Assert.That(new HotPotatoParserService().Parse("struct F<N> where N: const f32 { }").Succeeded, Is.False);
}