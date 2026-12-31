using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace HotPotato.Website.Build;

internal static class WebsiteNotices
{
	public static async Task Write(string repository, string website, string output)
	{
		var builder = new StringBuilder();
		var seen = new HashSet<string>(StringComparer.Ordinal);
		void Add(string title, string file)
		{
			var text = File.ReadAllText(file);
			_ = builder.AppendLine($"=== {title} ===");
			_ = builder.AppendLine(seen.Add(text) ? text : "(License text included above.)");
			_ = builder.AppendLine();
		}

		foreach (var file in Directory.EnumerateFiles(Path.Combine(website, "licenses"), "*.txt").Order())
			Add(Path.GetFileName(file), file);

		var shared = Path.Combine(repository, "packaging", "licenses");
		foreach (var name in new[] { "Antlr4.Runtime.Standard.txt", "Markdig.txt", })
			Add(name, Path.Combine(shared, name));

		var project = Path.Combine(website, "HotPotato.Playground", "obj", "project.assets.json");
		using var assets = JsonDocument.Parse(await File.ReadAllTextAsync(project));
		var roots = assets.RootElement.GetProperty("packageFolders").EnumerateObject()
			.Select(entry => entry.Name).ToArray();
		var libraries = assets.RootElement.GetProperty("libraries");
		foreach (var library in libraries.EnumerateObject())
		{
			if (library.Value.GetProperty("type").GetString() != "package")
				continue;

			var relative = library.Value.GetProperty("path").GetString()!;
			var folder = roots.Select(root => Path.Combine(root, relative)).First(Directory.Exists);
			foreach (var item in library.Value.GetProperty("files").EnumerateArray())
			{
				var file = item.GetString()!;
				if (IsNotice(Path.GetFileName(file)))
					Add($"{library.Name}/{file}", Path.Combine(folder, file));
			}
		}

		const string runtime = "Microsoft.NETCore.App.Runtime.Mono.browser-wasm";
		var packVersion = libraries.EnumerateObject()
			.First(library => library.Name.StartsWith("Microsoft.NET.Sdk.WebAssembly.Pack/", StringComparison.Ordinal))
			.Name.Split('/')[1];
		var dotnetRoot = Path.GetFullPath(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", ".."));
		string[] candidates =
		[
			Path.Combine(dotnetRoot, "packs", runtime, packVersion),
			.. roots.Select(root => Path.Combine(root, runtime.ToLowerInvariant(), packVersion)),
		];
		var pack = candidates.FirstOrDefault(Directory.Exists) ??
		           throw new InvalidOperationException($"Browser runtime notice pack not found: {runtime}/{packVersion}");
		foreach (var file in Directory.EnumerateFiles(pack).Where(file => IsNotice(Path.GetFileName(file))).Order())
			Add($"{runtime}/{packVersion}/{Path.GetFileName(file)}", file);

		var metadata = await CargoMetadata(Path.Combine(repository, "runtime", "web"));
		using var cargo = JsonDocument.Parse(metadata);
		foreach (var package in cargo.RootElement.GetProperty("packages").EnumerateArray())
		{
			if (package.GetProperty("source").ValueKind == JsonValueKind.Null)
				continue;

			var name = package.GetProperty("name").GetString()!;
			var version = package.GetProperty("version").GetString()!;
			var folder = Path.GetDirectoryName(package.GetProperty("manifest_path").GetString())!;
			var files = Directory.EnumerateFiles(folder).Where(file => IsNotice(Path.GetFileName(file))).ToList();
			if (package.GetProperty("license_file").GetString() is { } license)
				files.Add(Path.Combine(folder, license));

			if (files.Count == 0)
			{
				var fallback = Path.Combine(shared, $"{name}-{version}.txt");
				if (File.Exists(fallback))
					files.Add(fallback);
				else
					throw new InvalidOperationException($"Missing browser runtime notice for {name} {version}.");
			}
			foreach (var file in files.Distinct(StringComparer.Ordinal).Order())
				Add($"{name}/{version}/{Path.GetFileName(file)}", file);
		}

		await File.WriteAllTextAsync(Path.Combine(output, "THIRD-PARTY-NOTICES.txt"), builder.ToString());
	}

	private static bool IsNotice(string name) =>
		Regex.IsMatch(name, @"\A(LICENSE|COPYING|NOTICE|THIRD.PARTY.NOTICES)([._-]|$)", RegexOptions.IgnoreCase);

	private static async Task<string> CargoMetadata(string path)
	{
		var start = new ProcessStartInfo("cargo")
		{
			WorkingDirectory = path,
			UseShellExecute = false,
			RedirectStandardOutput = true,
		};
		foreach (var argument in new[]
		         {
			         "metadata", "--locked", "--format-version", "1", "--filter-platform", "wasm32-unknown-unknown",
		         })
			start.ArgumentList.Add(argument);

		using var process = Process.Start(start) ?? throw new InvalidOperationException("Could not start cargo.");
		var output = process.StandardOutput.ReadToEndAsync();
		await process.WaitForExitAsync();
		if (process.ExitCode != 0)
			throw new InvalidOperationException($"cargo metadata exited with code {process.ExitCode}.");

		return await output;
	}
}
