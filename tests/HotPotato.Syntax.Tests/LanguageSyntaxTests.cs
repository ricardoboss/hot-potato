using HotPotato.Syntax.Ast;
using NUnit.Framework;

namespace HotPotato.Syntax.Tests;

public sealed class LanguageSyntaxTests
{
	[TestCase("void F() { keep Acquire(); keep (Acquire()) { _ = Read(); } }")]
	[TestCase("void F(move File file) { keep move file; }")]
	[TestCase("enum State : u8 { [Default, Canonical] Ready = 1, Other = 1, }")]
	[TestCase("enum Event<T> { Data(T value), End, }")]
	[TestCase(
		"i32 Read(Result<i32?, ErrorType> result) { return match result { " +
		"Ok(Some(value)) => value, Ok(None) => 0, Error(_) => -1, }; }")]
	[TestCase(
		"i32 Read(Result<i32, ErrorType> result) { return match move result { " +
		"Ok(value) => value, Error(error) => return 0, }; }")]
	[TestCase(
		"class Screen { i32 width; public Screen(i32 width) { this.width = width; } " +
		"public i32 Width { get { return width; } } }")]
	[TestCase("struct Pair<T> where T: copyable { public T First { get; init; } public T Second { get; init; } }")]
	[TestCase("i32 F(i32 arg, { i32 offset, i32 scale = 2, },) { return G(arg, scale: scale, offset: offset,); }")]
	[TestCase("[Pure, NoAlloc,] u8 F() { return <u8>0xff; }")]
	[TestCase("bool Space(u8 value) { return value == ' '; }")]
	[TestCase("bool F() { return a === b && a !== c; }")]
	[TestCase("void F() { Call((_, _) => true); }")]
	[TestCase("borrow Screen Choose(Screen a, Screen b, bool first) { return first ? a : b; }")]
	[TestCase("void F() { match result { Ok(value) => { Call(value); Call(value); }, Error(_) => Call(), }; }")]
	[TestCase("i32 F() { return do { yield try Read(); } match { Ok(value) => value, Error(E _) => 0 }; }")]
	[TestCase("u32 F(bool test) { return if (test) { yield <u32>1; } else { yield <u32>2; }; }")]
	public void AgreedFormsParseAndLower(string text)
	{
		var result = new HotPotatoParserService().Parse(text);
		Assert.That(result.Succeeded, Is.True, string.Join(Environment.NewLine, result.Diagnostics));
		Assert.That(AstBuilder.Build(result), Is.Not.Null);
	}

	[TestCase("void F() { Call(x => x); }")]
	[TestCase("void F() { Call(() => ); }")]
	[TestCase("void F<T:>(T value) { }")]
	[TestCase("i32 F() { return 1<i32>; }")]
	[TestCase("namespace Wrong { }")]
	public void UnsupportedOrMalformedFormsAreRejected(string text) =>
		Assert.That(new HotPotatoParserService().Parse(text).Succeeded, Is.False);
}
