using HotPotato.Cli.Deployment;
using NUnit.Framework;

namespace HotPotato.Cli.Tests;

public sealed class TimeProtocolTests
{
	[TestCase("pool.ntp.org")]
	[TestCase("192.168.1.1")]
	[TestCase("clock")]
	[TestCase("a-b.lan")]
	public void EncodesServer(string server)
	{
		Assert.That(TimeProtocol.Encode(server), Is.EqualTo(System.Text.Encoding.ASCII.GetBytes(server)));
	}

	[TestCase("")]
	[TestCase("http://pool.ntp.org")]
	[TestCase("-a.lan")]
	[TestCase("a..lan")]
	[TestCase("a:123")]
	[TestCase("a b")]
	public void RejectsInvalidServer(string server)
	{
		Assert.That(() => TimeProtocol.Encode(server), Throws.ArgumentException);
	}

	[TestCase("+00:00", 0)]
	[TestCase("+01:00", 60)]
	[TestCase("-05:30", -330)]
	[TestCase("+23:59", 1439)]
	[TestCase("-23:59", -1439)]
	public void EncodesSignedUtcOffset(string offset, short minutes)
	{
		var payload = TimeProtocol.EncodeOffset(offset);
		Assert.That(System.Buffers.Binary.BinaryPrimitives.ReadInt16LittleEndian(payload), Is.EqualTo(minutes));
		var parse = HotPotato.Cli.CliApplication.Create().Parse(["device", "time", "offset", offset]);
		Assert.That(parse.Errors, Is.Empty);
	}

	[TestCase("")]
	[TestCase("01:00")]
	[TestCase("+1:00")]
	[TestCase("+00:60")]
	[TestCase("+24:00")]
	[TestCase("-24:00")]
	[TestCase("+aa:00")]
	public void RejectsInvalidUtcOffset(string offset)
	{
		Assert.That(() => TimeProtocol.EncodeOffset(offset), Throws.ArgumentException);
	}
}
