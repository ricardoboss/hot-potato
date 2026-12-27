using System.Numerics;
using HotPotato.Compiler.Types;
using NUnit.Framework;

namespace HotPotato.Compiler.Tests;

public sealed class PrimitiveTypeTests
{
    [TestCase(PrimitiveType.U8, PrimitiveType.U32, true)]
    [TestCase(PrimitiveType.U32, PrimitiveType.I64, true)]
    [TestCase(PrimitiveType.I32, PrimitiveType.U64, false)]
    [TestCase(PrimitiveType.U64, PrimitiveType.I64, false)]
    [TestCase(PrimitiveType.I64, PrimitiveType.I32, false)]
    [TestCase(PrimitiveType.Bool, PrimitiveType.U8, false)]
    public void ImplicitConversionsRequireLosslessRange(PrimitiveType from, PrimitiveType to, bool expected) =>
        Assert.That(from.CanConvertImplicitlyTo(to), Is.EqualTo(expected));

    [Test]
    public void FitsEntireU64RangeWithoutHostOverflow()
    {
        Assert.That(PrimitiveType.U64.Fits(BigInteger.Parse("18446744073709551615")), Is.True);
        Assert.That(PrimitiveType.U64.Fits(BigInteger.Parse("18446744073709551616")), Is.False);
        Assert.That(PrimitiveType.U64.Fits(-1), Is.False);
    }

    [Test]
    public void SignedBoundsAreInclusive()
    {
        Assert.That(PrimitiveType.I8.Fits(-128), Is.True);
        Assert.That(PrimitiveType.I8.Fits(127), Is.True);
        Assert.That(PrimitiveType.I8.Fits(-129), Is.False);
        Assert.That(PrimitiveType.I8.Fits(128), Is.False);
    }
}
