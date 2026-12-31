using System.Text.RegularExpressions;

namespace HotPotato.Website.Content;

public sealed record SiteEdition(string? Area, string Version, string SdkVersion)
{
	public bool Versioned => Area is not null;
	public bool IncludesCli => Area != "sdk";
	public bool IncludesSdk => Area != "cli";
	public string Root => Versioned ? $"/{Area}/v{Version}/" : "/";
	public string? CliVersion => Area == "cli" ? Version : null;

	internal IEnumerable<Section> Sections => Area switch
	{
		"sdk" => [new("SDK reference", ["reference/sdk", "reference/targets",]),],
		"cli" => Navigation.Sections.Select(section => new Section(section.Title,
			[.. section.Slugs.Where(slug => slug != "reference/sdk")])),
		_ => Navigation.Sections,
	};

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
