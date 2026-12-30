using NUnit.Framework;

namespace HotPotato.Cli.Tests;

public sealed class PackageTests
{
	[Test]
	public async Task AddsBuildableLocalLibraryAndRemovesIt()
	{
		var fixture = Directory.CreateTempSubdirectory("hp-package-cli-");
		try
		{
			var root = fixture.FullName;
			var version = (await CliProcess.Run("--version")).Output.Trim().Split('+')[0];
			foreach (var (name, ns) in new[] { ("app", "App"), ("lib", "Lib"), })
			{
				var project = fixture.CreateSubdirectory(name);
				var src = project.CreateSubdirectory("src");
				File.WriteAllText(Path.Combine(project.FullName, "hotpotato.toml"),
					$"[project]\nname = \"{name}\"\nversion = \"0.1.0\"\nsdk = \"{version}\"\n" +
					$"type = \"library\"\nnamespace = \"{ns}\"\n");
				File.WriteAllText(Path.Combine(src.FullName, "Main.hp"), name == "app"
					? "import Lib; public i32 Answer() { return Value(); }"
					: "public i32 Value() { return 42; }");
			}

			var app = Path.Combine(root, "app");
			var add = await CliProcess.RunInDirectory(app, "package", "add", "lib", "--path", "../lib");
			Assert.That(add.ExitCode, Is.Zero, add.Error);
			var build = await CliProcess.RunInDirectory(app, "build");
			Assert.That(build.ExitCode, Is.Zero, build.Error);
			var remove = await CliProcess.RunInDirectory(app, "package", "remove", "lib");
			Assert.That(remove.ExitCode, Is.Zero, remove.Error);
			Assert.That((await CliProcess.RunInDirectory(app, "build")).ExitCode, Is.EqualTo(1));
		}
		finally
		{
			fixture.Delete(recursive: true);
		}
	}
}
