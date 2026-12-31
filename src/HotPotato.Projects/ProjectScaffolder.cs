using System.Globalization;
using System.Text;
using HotPotato.Compiler;
using Semver;

namespace HotPotato.Projects;

public static class ProjectScaffolder
{
	public static string CreateApplication(string directory, string name, string? target, string cliVersion)
	{
		if (!ProjectManifest.IsValidPackageName(name))
			throw new ProjectException(
				"Project name must start with a letter or digit and use only letters, digits, hyphens or underscores.");

		if (target is not null && !TargetManifest.Ids.Contains(target, StringComparer.Ordinal))
			throw new ProjectException(
				$"Unknown target '{target}'. Supported targets: {string.Join(", ", TargetManifest.Ids)}.");

		var root = Path.GetFullPath(Path.Combine(directory, name));
		if (Directory.Exists(root) || File.Exists(root))
			throw new ProjectException($"Project directory already exists: {root}");

		var segments = name.Split(['-', '_'], StringSplitOptions.RemoveEmptyEntries);
		var projectNamespace = string.Concat(segments.Select(segment => char.ToUpperInvariant(segment[0]) + segment[1..]));
		if (char.IsDigit(projectNamespace[0]))
			projectNamespace = "_" + projectNamespace;

		var sdk = SemVersion.Parse(ProjectResolver.CurrentSdkVersion, SemVersionStyles.Strict);
		var minimum = sdk.ToString().Split('+')[0];
		var maximum = string.Create(CultureInfo.InvariantCulture, $"{sdk.Major}.{sdk.Minor + 1}.0");
		var manifest = $"""
			[project]
			name = "{name}"
			version = "0.1.0"
			sdk = ">={minimum} <{maximum}"
			type = "application"
			namespace = "{projectNamespace}"
			""" + "\n";
		if (target is not null)
			manifest += $"target = \"{target}\"\n";

		if (SemVersion.Parse(cliVersion, SemVersionStyles.Strict).IsPrerelease)
			manifest += "\n[toolchain]\nallow-prerelease = true\n";

		Directory.CreateDirectory(Path.Combine(root, "src"));
		WriteNew(Path.Combine(root, ProjectManifest.FileName), manifest);
		WriteNew(Path.Combine(root, ".gitignore"), "build/\nhotpotato.override.toml\n");
		WriteNew(Path.Combine(root, "src", "Main.hp"), """
			import Core.Components;

			class Application : StatelessComponent {}

			[EntryPoint, NonBlocking]
			public ComponentDescription Start() {
			    return new Application();
			}

			[Pure, NoAlloc, NonBlocking]
			public i32 Answer() {
			    return 42;
			}
			""" + "\n");

		return root;
	}

	private static void WriteNew(string path, string contents)
	{
		using var stream = new FileStream(path, FileMode.CreateNew);
		using var writer = new StreamWriter(stream, new UTF8Encoding(false));
		writer.Write(contents);
	}
}
