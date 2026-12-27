using HotPotato.Syntax.Ast;
using NUnit.Framework;

namespace HotPotato.Syntax.Tests;

public sealed class CallableTypeTests
{
    [TestCase("void Function()")]
    [TestCase("i32 Function(i32, i32,)")]
    [TestCase("void Function(Screen)")]
    [TestCase("void Function(mutable Screen)")]
    [TestCase("void Function(move Screen)")]
    [TestCase("borrow Screen Function(Screen)")]
    [TestCase("void Function(i32 Function(Screen))")]
    [TestCase("bool Function(move Screen, void Function(mutable Screen))")]
    [TestCase("[Pure, NoAlloc] i32 Function(i32)")]
    [TestCase("i32 Function(i32) Function()")]
    [TestCase("i32 Function(i32)?")]
    public void AcceptsCallableTypes(string type)
    {
        var result = new HotPotatoParserService().Parse($"void Dispatch({type} callback) {{ }}");
        Assert.That(result.Diagnostics, Is.Empty, string.Join(Environment.NewLine, result.Diagnostics));
        Assert.That(AstBuilder.Build(result), Is.Not.Null);
    }

    [Test]
    public void NestedCallableRetainsEffectsAndOwnership()
    {
        const string source = "void Dispatch([Pure, NoAlloc] borrow Screen Function(move Screen, void Function(mutable Screen)) callback) { }";
        var result = new HotPotatoParserService().Parse(source);
        Assert.That(result.Diagnostics, Is.Empty);
        var function = AstBuilder.Build(result)!.Children.Single();
        var parameter = function.Children.Single(node => node.Kind == "parameterList").Children.Single();
        var callable = parameter.Children.Single(node => node.Kind == "callableType");
        Assert.That(callable.Children.Single(node => node.Kind == "attributes").Children.Select(node => node.Value), Is.EqualTo(new[] { "Pure", "NoAlloc" }));
        Assert.That(callable.Children.Single(node => node.Kind == "accessMode").Value, Is.EqualTo("borrow"));
        Assert.That(callable.Children.Single(node => node.Kind == "type").Value, Is.EqualTo("Screen"));
        var inputs = callable.Children.Single(node => node.Kind == "callableParameterList").Children;
        Assert.That(inputs[0].Children.Single(node => node.Kind == "accessMode").Value, Is.EqualTo("move"));
        var nested = inputs[1].Children.Single(node => node.Kind == "callableType");
        Assert.That(nested.Children.Single(node => node.Kind == "type").Value, Is.EqualTo("void"));
        Assert.That(nested.Children.Single(node => node.Kind == "callableParameterList").Children.Single().Children.Single(node => node.Kind == "accessMode").Value, Is.EqualTo("mutable"));
    }

    [TestCase("void Dispatch(func(i32) -> i32 callback) { }")]
    [TestCase("void Dispatch(i32 Function(i32 value) callback) { }")]
    [TestCase("void Dispatch(i32 Function(,) callback) { }")]
    [TestCase("void Dispatch(i32 Function callback) { }")]
    public void RejectsMalformedCallableTypes(string source) =>
        Assert.That(new HotPotatoParserService().Parse(source).Succeeded, Is.False);
}
