using NUnit.Framework;

namespace HotPotato.Compiler.Tests;

public sealed class InterfaceTests
{
	[Test]
	public void AcceptsStaticAbstractContractsAndTheirComposition()
	{
		var result = new CompilerService().Compile("""
			interface IAddition<T> { static abstract T operator +(borrow T left, borrow T right); }
			interface INumber<T> : IAddition<T> { static abstract bool operator <(borrow T left, borrow T right); }
			public u32 Answer() { return 42; }
			""");
		Assert.That(result.Diagnostics, Is.Empty, string.Join(Environment.NewLine, result.Diagnostics));
	}

	[Test]
	public void SpecializesSdkArithmeticInterfacesWithoutKnowingTheirNames()
	{
		var result = new CompilerService().Compile("""
			import Core.Math;
			T Add<T>(borrow T a, borrow T b) where T: IAddition<T> { return a + b; }
			T Twice<T>(borrow T a) where T: INumber<T> { return Add(a, a); }
			const u16 Answer = Add(<u8>40, <u16>2);
			const u32 Other = Twice(<u32>21);
			""");
		Assert.That(result.Diagnostics, Is.Empty, string.Join(Environment.NewLine, result.Diagnostics));
		Assert.That(result.Program!.Globals.Select(global => global.Bits), Is.EqualTo(new[] { 42UL, 42UL, }));
	}

	[Test]
	public void UserDefinedTypesImplementTheSameOperatorContracts()
	{
		var result = new CompilerService().Compile("""
			import Core.Math;
			struct Pair : IAddition<Pair> {
			    public u32 Value;
			    public static Pair operator +(borrow Pair left, borrow Pair right) {
			        return new Pair { Value = left.Value + right.Value };
			    }
			}
			T Add<T>(borrow T a, borrow T b) where T: IAddition<T> { return a + b; }
			public u32 Answer() {
			    var a = new Pair { Value = 20 };
			    var b = new Pair { Value = 22 };
			    var sum = Add(a, b);
			    return sum.Value;
			}
			""");
		Assert.That(result.Diagnostics, Is.Empty, string.Join(Environment.NewLine, result.Diagnostics));
		Assert.That(result.Program!.Functions.Select(function => function.Name),
			Does.Contain("$operator:Pair:+:2"));
	}

	[Test]
	public void AdditionDoesNotRequireCopyability()
	{
		var result = new CompilerService().Compile("""
			import Core.Math;
			struct Text : IAddition<Text> {
			    public string Value;
			    public static Text operator +(borrow Text left, borrow Text right) {
			        return new Text { Value = left.Value.Clone() };
			    }
			}
			T Add<T>(borrow T a, borrow T b) where T: IAddition<T> { return a + b; }
			public u32 Answer() {
			    var a = new Text { Value = "abcdef" };
			    var b = new Text { Value = "ignored" };
			    var result = Add(a, b);
			    return result.Value.ByteLength;
			}
			""");
		Assert.That(result.Diagnostics, Is.Empty, string.Join(Environment.NewLine, result.Diagnostics));
	}

	[Test]
	public void InterfaceRequirementsPropagateOnlyIfDeclared()
	{
		var result = new CompilerService().Compile("""
			interface ICopy<T> where T: copyable {}
			interface IValue<T> : ICopy<T> {}
			struct Pair : IValue<Pair> { public u32 Value; }
			T Copy<T>(T a) where T: IValue<T> { return a; }
			public u32 Answer() {
			    var pair = new Pair { Value = 42 };
			    var copy = Copy(pair);
			    return copy.Value;
			}
			""");
		Assert.That(result.Diagnostics, Is.Empty, string.Join(Environment.NewLine, result.Diagnostics));
	}

	[Test]
	public void StaticAbstractMethodsResolveToConcreteSdkAndUserImplementations()
	{
		var result = new CompilerService().Compile("""
			import Core.Math;
			interface IDefault<T> { static abstract T Create(); }
			struct Pair : IDefault<Pair> {
			    public u32 Value;
			    public static Pair Create() { return new Pair { Value = 42 }; }
			}
			T Create<T>() where T: IDefault<T> { return T.Create(); }
			T Increment<T>(borrow T a) where T: INumber<T> { return a + T.One(); }
			const u32 Answer = Increment(<u32>41);
			public u32 Other() {
			    var pair = Create<Pair>();
			    return pair.Value;
			}
			""");
		Assert.That(result.Diagnostics, Is.Empty, string.Join(Environment.NewLine, result.Diagnostics));
		Assert.That(result.Program!.Globals.Single().Bits, Is.EqualTo(42UL));
	}

	[TestCase("interface I<T> { static abstract T Create(); } struct P : I<P> { public u32 Value; }")]
	[TestCase("interface ICopy<T> where T: copyable {} struct Text : ICopy<Text> { public string Value; }")]
	[TestCase("interface I<T> { static abstract T operator +(T left, T right); }")]
	[TestCase("import Core.Math; T F<T>(borrow T a, borrow T b) where T: IAddition<T> { return a; }")]
	[TestCase("import Core.Math; struct P : IAddition<P> { public u32 Value; }")]
	[TestCase("import Core.Math; struct P : IAddition<P> { public u32 Value; public static u32 operator +(P a, P b) { return 0; } }")]
	[TestCase("import Core.Math; T F<T>(T a, T b) where T: copyable, IAddition<T> { return a - b; }")]
	[TestCase("import Core.Math; T F<T>(T a, T b) where T: copyable, IAddition<T> { return a + b; } void G() { _ = F(true, false); }")]
	[TestCase("import Core.Math; T F<T>(T a, T b) where T: copyable, IAddition<T> { return a + b; } T G<T>(T a) where T: copyable { return F(a, a); }")]
	[TestCase("interface I<T> { abstract T operator +(T a, T b); }")]
	[TestCase("interface I<T> { static abstract T operator +(T a, T b, T c); }")]
	[TestCase("interface I<T> { static abstract T operator +(T a, T b); static abstract T operator +(T x, T y); }")]
	[TestCase("interface I<T> : I<T> { }")]
	[TestCase("interface I<T> : Unknown<T> { }")]
	[TestCase("interface I<T> : J<T> { } interface J<T> : I<T> { }")]
	[TestCase("interface I<T> { static abstract U operator +(T a, T b); }")]
	[TestCase("abstract class Base {} struct Clock : Base {}")]
	[TestCase("interface I<T> { static abstract T operator +(T a, T b); } public external struct u32 : I<u32> {}")]
	public void RejectsInvalidContracts(string source)
	{
		var result = new CompilerService().Compile(source);
		Assert.That(result.Succeeded, Is.False);
	}
}
