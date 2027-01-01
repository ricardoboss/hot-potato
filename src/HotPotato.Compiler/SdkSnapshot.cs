using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Semver;

namespace HotPotato.Compiler;

public sealed class SdkSnapshot
{
	private static readonly Lazy<SdkSnapshot> bundled = new(LoadBundled);
	private readonly IReadOnlyDictionary<string, byte[]> files;
	private readonly Dictionary<string, TargetManifest> targets;
	private readonly SemVersionRange? compilerRange;

	private SdkSnapshot(string version, IReadOnlyDictionary<string, byte[]> files, string? location = null)
	{
		Version = version;
		Location = location;
		this.files = files;
		if (files.TryGetValue("COMPILER", out var compiler))
		{
			CompilerRange = ReadText(compiler).Trim();
			if (!SemVersionRange.TryParse(CompilerRange, out compilerRange))
				throw new InvalidDataException($"SDK {version} has an invalid COMPILER version range: '{CompilerRange}'.");
		}

		targets = files.Where(pair => pair.Key.StartsWith("targets/", StringComparison.Ordinal) &&
		                              pair.Key.EndsWith(".json", StringComparison.Ordinal))
			.Select(pair => TargetManifest.Parse(pair.Key, pair.Value))
			.ToDictionary(target => target.Id, StringComparer.Ordinal);
		using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
		foreach (var (path, bytes) in files.OrderBy(pair => pair.Key, StringComparer.Ordinal))
		{
			hash.AppendData(Encoding.UTF8.GetBytes(path));
			hash.AppendData([0]);
			hash.AppendData(SHA256.HashData(bytes));
		}

		Hash = Convert.ToHexString(hash.GetHashAndReset());
	}

	public static SdkSnapshot Bundled => bundled.Value;

	public static string CompilerVersion { get; } =
		typeof(SdkSnapshot).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion;

	public string Version { get; }
	public string? CompilerRange { get; }

	public string Hash { get; }

	public string? Location { get; }

	public IEnumerable<string> TargetIds => targets.Keys.Order(StringComparer.Ordinal);
	public string? ProjectDocumentation => Documentation(DocumentationFiles.ProjectPath);

	public string? CompilerCompatibilityError(string version) =>
		compilerRange is not null && !compilerRange.Contains(SemVersion.Parse(version, SemVersionStyles.Strict))
			? $"SDK {Version} requires compiler {CompilerRange}; the selected compiler is {version}."
			: null;

	public string? NamespaceDocumentation(string name) =>
		DocumentationFiles.SdkNamespacePath(name) is { } path ? Documentation(path) : null;

	private string? Documentation(string path) => files.TryGetValue(path, out var bytes) ? ReadText(bytes).Trim() : null;

	public TargetManifest Target(string id) =>
		targets.TryGetValue(id, out var manifest)
			? manifest
			: throw new ArgumentException($"Unknown target '{id}'. Supported targets: {string.Join(", ", TargetIds)}.");

	public SdkSnapshot WithVersion(string version) => new(version, files);

	internal IEnumerable<(string Namespace, string Directory, string Text)> Sources(TargetManifest? target)
	{
		foreach (var (path, bytes) in files.Where(pair => !pair.Key.Contains('/') &&
		                                                pair.Key.EndsWith(".hp", StringComparison.Ordinal))
			         .OrderBy(pair => pair.Key, StringComparer.Ordinal))
			yield return (path[..^".hp".Length], "sdk", ReadText(bytes));

		if (target is null)
			yield break;

		foreach (var declaration in target.Declarations)
		{
			var path = $"targets/{target.Id}/{declaration}.hp";
			if (!files.TryGetValue(path, out var bytes))
				throw new InvalidOperationException($"Missing target SDK declaration: {path}.");

			yield return (declaration, $"sdk/targets/{target.Id}", ReadText(bytes));
		}
	}

	public static SdkSnapshot? ReadInstalled(string directory)
	{
		var releasePath = Path.Combine(directory, "release.json");
		if (!File.Exists(releasePath))
			return null;

		using var json = JsonDocument.Parse(File.ReadAllBytes(releasePath));
		var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
		foreach (var entry in json.RootElement.GetProperty("files").EnumerateArray())
		{
			var path = entry.GetProperty("path").GetString()!;
			if (!path.StartsWith("sdk/", StringComparison.Ordinal))
				continue;

			var relative = path["sdk/".Length..];

			if (relative.Split('/').Any(part => part is "" or "." or ".." || part.Contains('\\') || part.Contains(':')))
				throw new InvalidDataException($"Invalid SDK snapshot path: {path}.");

			var bytes = File.ReadAllBytes(Path.Combine(directory, path));
			var expected = entry.GetProperty("sha256").GetString();
			if (!string.Equals(
				    Convert.ToHexString(SHA256.HashData(bytes)),
				    expected,
				    StringComparison.OrdinalIgnoreCase))
				throw new InvalidDataException($"SDK snapshot checksum mismatch: {path}.");

			files.Add(relative, bytes);
		}

		if (!files.Remove("VERSION", out var version))
		{
			if (files.Count == 0)
				return null;

			throw new InvalidDataException("Installed SDK snapshot is missing VERSION.");
		}

		if (files.Keys.All(path => path.Contains('/') || !path.EndsWith(".hp", StringComparison.Ordinal)))
			throw new InvalidDataException("Installed SDK snapshot has no core sources.");

		return new(ReadText(version).Trim(), files, Path.Combine(directory, "sdk"));
	}

	private static SdkSnapshot LoadBundled()
	{
		var assembly = typeof(SdkSnapshot).Assembly;
		var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
		const string versionResource = "HotPotato.SdkVersion";
		foreach (var resource in assembly.GetManifestResourceNames())
		{
			var path = resource switch
			{
				_ when resource.StartsWith("HotPotato.Sdk.", StringComparison.Ordinal) =>
					resource["HotPotato.Sdk.".Length..].Replace('\\', '/'),
				_ when resource.StartsWith(TargetManifest.Prefix, StringComparison.Ordinal) =>
					"targets/" + resource[TargetManifest.Prefix.Length..],
				_ when resource.StartsWith(TargetManifest.DeclarationPrefix, StringComparison.Ordinal) =>
					"targets/" + resource[TargetManifest.DeclarationPrefix.Length..].Replace('\\', '/'),
				_ => null,
			};
			if (path is not null)
				files.Add(path, ReadResource(resource));
		}

		return new(ReadText(ReadResource(versionResource)).Trim(), files);

		byte[] ReadResource(string resource)
		{
			using var stream = assembly.GetManifestResourceStream(resource)!;
			using var memory = new MemoryStream();
			stream.CopyTo(memory);

			return memory.ToArray();
		}
	}

	private static string ReadText(byte[] bytes)
	{
		using var reader = new StreamReader(new MemoryStream(bytes));

		return reader.ReadToEnd();
	}
}
