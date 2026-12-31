using System.Text.Json;

namespace HotPotato.Compiler;

public sealed class TargetManifest
{
	internal const string Prefix = "HotPotato.Targets.";
	internal const string DeclarationPrefix = "HotPotato.TargetSdk.";

	private TargetManifest(string id, IReadOnlyList<string> declarations)
	{
		Id = id;
		Declarations = declarations;
	}

	public string Id { get; }

	internal IReadOnlyList<string> Declarations { get; }

	public static IEnumerable<string> Ids => SdkSnapshot.Bundled.TargetIds;

	public static TargetManifest Get(string id) => SdkSnapshot.Bundled.Target(id);

	internal static TargetManifest Parse(string path, byte[] bytes)
	{
		using var json = JsonDocument.Parse(bytes);
		var root = json.RootElement;
		var id = root.GetProperty("id").GetString()!;

		if (root.GetProperty("schema").GetInt32() != 1 || path != $"targets/{id}.json")
			throw new InvalidOperationException($"Invalid SDK target manifest: {path}.");

		var declarations = root.GetProperty("declarations")
			.EnumerateArray()
			.Select(value => value.GetString()!)
			.ToArray();

		if (declarations.Distinct(StringComparer.Ordinal).Count() != declarations.Length)
			throw new InvalidOperationException($"Duplicate declarations in target manifest '{id}'.");

		return new(id, declarations);
	}
}
