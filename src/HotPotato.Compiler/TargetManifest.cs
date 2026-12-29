using System.Text.Json;

namespace HotPotato.Compiler;

public sealed class TargetManifest
{
	internal const string Prefix = "HotPotato.Targets.";
	internal const string DeclarationPrefix = "HotPotato.TargetSdk.";
	private static readonly Lazy<Dictionary<string, TargetManifest>> manifests = new(Load);

	private TargetManifest(string id, IReadOnlyList<string> declarations)
	{
		Id = id;
		Declarations = declarations;
	}

	public string Id { get; }

	internal IReadOnlyList<string> Declarations { get; }

	public static IEnumerable<string> Ids => manifests.Value.Keys.Order(StringComparer.Ordinal);

	public static TargetManifest Get(string id) =>
		manifests.Value.TryGetValue(id, out var manifest)
			? manifest
			: throw new ArgumentException($"Unknown target '{id}'. Supported targets: {string.Join(", ", Ids)}.");

	private static Dictionary<string, TargetManifest> Load()
	{
		var assembly = typeof(TargetManifest).Assembly;
		var result = new Dictionary<string, TargetManifest>(StringComparer.Ordinal);

		foreach (var resource in assembly.GetManifestResourceNames()
			         .Where(name => name.StartsWith(Prefix, StringComparison.Ordinal)))
		{
			using var stream = assembly.GetManifestResourceStream(resource)!;
			using var json = JsonDocument.Parse(stream);
			var root = json.RootElement;
			var id = root.GetProperty("id").GetString()!;

			if (root.GetProperty("schema").GetInt32() != 1 || resource != $"{Prefix}{id}.json")
				throw new InvalidOperationException($"Invalid bundled target manifest: {resource}.");

			var declarations = root.GetProperty("declarations")
				.EnumerateArray()
				.Select(value => value.GetString()!)
				.ToArray();

			if (declarations.Distinct(StringComparer.Ordinal).Count() != declarations.Length)
				throw new InvalidOperationException($"Duplicate declarations in target manifest '{id}'.");

			result.Add(id, new(id, declarations));
		}

		return result;
	}
}
