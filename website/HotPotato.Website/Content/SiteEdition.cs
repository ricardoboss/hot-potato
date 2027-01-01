using System.Text.RegularExpressions;

namespace HotPotato.Website.Content;

public sealed record SiteEdition(string? Area, string Version, string SdkVersion)
{
	public bool Versioned => Area is not null;
	public bool IncludesCli => Area != "sdk";
	public bool IncludesSdk => Area != "cli";
	public string Root => Versioned ? $"/{Area}/v{Version}/" : "/";
	public string? CliVersion => Area == "cli" ? Version : null;
	public string DocumentationSlug => Versioned ? "" : "docs";

	public IReadOnlyList<string> SdkNamespaces { get; init; } = [];
	public IReadOnlyDictionary<string, string[]> SdkDeclarations { get; init; } = new Dictionary<string, string[]>();

	internal IEnumerable<Section> Sections
	{
		get
		{
			if (IncludesCli)
				foreach (var section in Navigation.Sections)
					yield return section;

			if (IncludesSdk)
			{
				yield return new("SDK reference",
				[
					"reference/sdk",
					.. SdkNamespaces.SelectMany(NamespacePages),
				]);
				yield return new("Targets", ["reference/targets"]);
			}
		}
	}

	private IEnumerable<string> NamespacePages(string name)
	{
		yield return SdkReference.NamespaceSlug(name);
		foreach (var declaration in SdkDeclarations.GetValueOrDefault(name) ?? [])
			yield return SdkReference.DeclarationSlug(name, declaration);
	}

	public string ArticlePath(string slug) => Link(slug.Length == 0 ? "/" : $"/{slug}/");

	public string Link(string path)
	{
		if (!path.StartsWith('/') || path.StartsWith("//", StringComparison.Ordinal))
			return path;

		if (Area == "cli" && (path.StartsWith("/reference/sdk/", StringComparison.Ordinal) ||
		                     path.StartsWith("/reference/targets/", StringComparison.Ordinal)))
			return $"/sdk/v{SdkVersion}{path}";

		return Root + path.TrimStart('/');
	}

	internal static SiteEdition Read(string repository, string? area)
	{
		var cli = ReadVersion(Path.Combine(repository, "VERSION"));
		var sdk = ReadVersion(Path.Combine(repository, "sdk", "VERSION"));

		return new(area, area == "sdk" ? sdk : cli, sdk);
	}

	private static string ReadVersion(string path)
	{
		var version = File.ReadAllText(path).Trim();
		if (!Regex.IsMatch(version, @"\A(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)(-[0-9A-Za-z-]+(\.[0-9A-Za-z-]+)*)?\z"))
			throw new InvalidOperationException($"Invalid release version in {path}.");

		return version;
	}
}
