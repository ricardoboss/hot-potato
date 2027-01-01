using System.Net;
using HotPotato.Cli.Toolchain;
using NUnit.Framework;
using Semver;

namespace HotPotato.Cli.Tests;

public sealed class UpdateCheckerTests
{
	[Test]
	public async Task ChecksDailyAndNotifiesEachVersionOnceAcrossInstances()
	{
		var fixture = Directory.CreateTempSubdirectory("hp-updates-");
		try
		{
			var clock = new UpdateTestClock(new(2026, 12, 31, 12, 0, 0, TimeSpan.Zero));
			var catalog = """
				[
					{"tag_name":"sdk/v99.0.0","draft":false,"prerelease":false},
					{"tag_name":"zed/v99.0.0","draft":false,"prerelease":false},
					{"tag_name":"v99.0.0","draft":false,"prerelease":false},
					{"tag_name":"cli/v99.0.0","draft":true,"prerelease":false},
					{"tag_name":"cli/vinvalid","draft":false,"prerelease":false},
					{"tag_name":"cli/v1.3.0-pre.1","draft":false,"prerelease":true},
					{"tag_name":"cli/v1.2.0","draft":false,"prerelease":false}
				]
				""";
			using var handler = new UpdateHttpHandler(_ => new(HttpStatusCode.OK) { Content = new StringContent(catalog), });
			using var http = new HttpClient(handler);
			var installed = SemVersion.Parse("1.0.0", SemVersionStyles.Strict);
			var checker = new UpdateChecker(fixture.FullName, http, clock);
			Assert.That(await checker.Check(installed, false, false, default), Is.EqualTo("1.2.0"));
			var second = new UpdateChecker(fixture.FullName, http, clock);
			Assert.That(await second.Check(installed, false, false, default), Is.Null);
			Assert.That(await second.Check(installed, true, false, default), Is.EqualTo("1.3.0-pre.1"));
			Assert.That(await second.Check(installed, true, false, default), Is.Null);
			Assert.That(handler.Requests, Is.EqualTo(1));

			clock.Now += TimeSpan.FromHours(23);
			Assert.That(await checker.Check(installed, false, false, default), Is.Null);
			Assert.That(handler.Requests, Is.EqualTo(1));
			clock.Now += TimeSpan.FromHours(1);
			catalog = """[{"tag_name":"cli/v1.4.0","draft":false,"prerelease":false}]""";
			Assert.That(await checker.Check(installed, false, false, default), Is.EqualTo("1.4.0"));
			Assert.That(handler.Requests, Is.EqualTo(2));
			Assert.That(await second.Check(installed, false, false, default), Is.Null);
			Assert.That(await second.Check(installed, false, true, default), Is.EqualTo("1.4.0"));
			Assert.That(handler.Requests, Is.EqualTo(3));
			Assert.That(await second.Check(SemVersion.Parse("1.4.0+build", SemVersionStyles.Strict), false, false, default),
				Is.Null);
		}
		finally
		{
			fixture.Delete(true);
		}
	}

	[Test]
	public async Task ThrottlesFailedChecksAndAllowsExplicitRetry()
	{
		var fixture = Directory.CreateTempSubdirectory("hp-update-failure-");
		try
		{
			var unavailable = true;
			using var handler = new UpdateHttpHandler(_ => unavailable
				? new(HttpStatusCode.ServiceUnavailable)
				: new(HttpStatusCode.OK)
				{
					Content = new StringContent("""[{"tag_name":"cli/v1.1.0","draft":false,"prerelease":false}]"""),
				});
			using var http = new HttpClient(handler);
			var clock = new UpdateTestClock(new(2026, 12, 31, 12, 0, 0, TimeSpan.Zero));
			var checker = new UpdateChecker(fixture.FullName, http, clock);
			var installed = SemVersion.Parse("1.0.0", SemVersionStyles.Strict);
			Assert.ThrowsAsync<HttpRequestException>(() => checker.Check(installed, false, false, default));
			Assert.That(await checker.Check(installed, false, false, default), Is.Null);
			Assert.That(handler.Requests, Is.EqualTo(1));
			unavailable = false;
			Assert.That(await checker.Check(installed, false, true, default), Is.EqualTo("1.1.0"));
			Assert.That(handler.Requests, Is.EqualTo(2));
		}
		finally
		{
			fixture.Delete(true);
		}
	}

	[Test]
	public void DoesNotStartConcurrentChecksWhileCacheIsLocked()
	{
		var fixture = Directory.CreateTempSubdirectory("hp-update-concurrent-");
		try
		{
			using var updateLock = File.Open(Path.Combine(fixture.FullName, "updates.lock"), FileMode.OpenOrCreate,
				FileAccess.ReadWrite, FileShare.None);
			using var handler = new UpdateHttpHandler(_ => throw new InvalidOperationException("Unexpected request."));
			using var http = new HttpClient(handler);
			var checker = new UpdateChecker(fixture.FullName, http, new UpdateTestClock(new(2026, 12, 31, 12, 0, 0, TimeSpan.Zero)));
			Assert.ThrowsAsync<IOException>(() => checker.Check(SemVersion.Parse("1.0.0", SemVersionStyles.Strict),
				false, false, default));
			Assert.That(handler.Requests, Is.Zero);
		}
		finally
		{
			fixture.Delete(true);
		}
	}

	[Test]
	public async Task FindsCliReleasesOnLaterPages()
	{
		var fixture = Directory.CreateTempSubdirectory("hp-update-pagination-");
		try
		{
			const string unrelated = """{"tag_name":"sdk/v9.0.0","draft":false,"prerelease":false}""";
			using var handler = new UpdateHttpHandler(request => new(HttpStatusCode.OK)
			{
				Content = new StringContent(request.RequestUri!.Query.EndsWith("page=1", StringComparison.Ordinal)
					? "[" + string.Join(",", Enumerable.Repeat(unrelated, 100)) + "]"
					: """[{"tag_name":"cli/v2.0.0","draft":false,"prerelease":false}]"""),
			});
			using var http = new HttpClient(handler);
			var checker = new UpdateChecker(fixture.FullName, http, new UpdateTestClock(new(2026, 12, 31, 12, 0, 0, TimeSpan.Zero)));
			Assert.That(await checker.Check(SemVersion.Parse("1.0.0", SemVersionStyles.Strict), false, false, default),
				Is.EqualTo("2.0.0"));
			Assert.That(handler.Requests, Is.EqualTo(2));
		}
		finally
		{
			fixture.Delete(true);
		}
	}

	[Test]
	public void ReadsUserOptOutAndPrereleasePreference()
	{
		var fixture = Directory.CreateTempSubdirectory("hp-update-config-");
		try
		{
			Assert.That(UpdateSettings.Read(fixture.FullName).Enabled, Is.True);
			Assert.That(UpdateSettings.Read(fixture.FullName).AllowPrerelease, Is.False);
			File.WriteAllText(Path.Combine(fixture.FullName, "config.toml"),
				"check-for-updates = false\nallow-prerelease-updates = true\n");
			var settings = UpdateSettings.Read(fixture.FullName);
			Assert.That(settings.Enabled, Is.False);
			Assert.That(settings.AllowPrerelease, Is.True);
		}
		finally
		{
			fixture.Delete(true);
		}
	}

	[TestCase("[toolchain]\nallow-prerelease = true", false, true)]
	[TestCase("[toolchain]\nallow-prerelease = false", true, false)]
	[TestCase("[toolchain]\ncli = \"1.1.0-pre.1\"", false, true)]
	[TestCase("[toolchain]\ncli = \"1.1.0\"", true, false)]
	[TestCase("[toolchain", true, true)]
	public void HonorsProjectPrereleasePolicyWithoutRequiringValidProjectForStandaloneCheck(string manifest,
		bool userAllowsPrerelease, bool expected)
	{
		var fixture = Directory.CreateTempSubdirectory("hp-update-policy-");
		try
		{
			File.WriteAllText(Path.Combine(fixture.FullName, "hotpotato.toml"), manifest);
			var result = CliApplication.Create().Parse(["--check-for-updates"]);
			var settings = new UpdateSettings { AllowPrerelease = userAllowsPrerelease, };
			Assert.That(UpdateCommand.AllowPrerelease(result, settings, fixture.FullName), Is.EqualTo(expected));
		}
		finally
		{
			fixture.Delete(true);
		}
	}

	[TestCase("build", true, false, true)]
	[TestCase("watch", true, false, true)]
	[TestCase("device", true, false, true)]
	[TestCase("format", false, false, false)]
	[TestCase("build", true, true, false)]
	[TestCase("lsp", true, false, false)]
	[TestCase("__complete", true, false, false)]
	[TestCase("dev", true, false, false)]
	[TestCase("--version", true, false, false)]
	[TestCase("--info", true, false, false)]
	public void ChecksOnlyHumanCommands(string command, bool interactive, bool ci, bool expected) =>
		Assert.That(UpdateCommand.ShouldCheck([command], interactive, ci), Is.EqualTo(expected));

	[Test]
	public void SkipsHelpEvenForHumanCommands() =>
		Assert.That(UpdateCommand.ShouldCheck(["build", "--help"], true, false), Is.False);
}
