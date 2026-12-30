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
}
