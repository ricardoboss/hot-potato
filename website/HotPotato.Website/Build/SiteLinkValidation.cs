using System.Net;
using System.Text.RegularExpressions;
using HotPotato.Website.Content;

namespace HotPotato.Website.Build;

internal static partial class SiteLinkValidation
{
	[GeneratedRegex("\\bid=\"([^\"]+)\"")]
	private static partial Regex Ids();

	[GeneratedRegex("\\bhref=\"([^\"]+)\"")]
	private static partial Regex Links();

	public static void Validate(SiteEdition edition, IReadOnlyDictionary<string, Article> articles)
	{
		var anchors = articles.ToDictionary(pair => pair.Key,
			pair => Ids().Matches(pair.Value.Html).Select(match => WebUtility.HtmlDecode(match.Groups[1].Value))
				.ToHashSet(StringComparer.Ordinal), StringComparer.Ordinal);
		foreach (var article in articles.Values)
			foreach (Match match in Links().Matches(article.Html))
			{
				var link = WebUtility.HtmlDecode(match.Groups[1].Value);
				if (link.StartsWith('#'))
					throw new InvalidOperationException($"Fragment-only link in {article.Slug}: {link}");

				if (!link.StartsWith(edition.Root, StringComparison.Ordinal) || link.StartsWith("//", StringComparison.Ordinal))
					continue;

				var parts = link[edition.Root.Length..].Split('#', 2);
				var slug = parts[0].TrimEnd('/');
				if (slug.Length == 0 || !parts[0].EndsWith('/'))
					continue;

				if (!anchors.TryGetValue(slug, out var ids))
					throw new InvalidOperationException($"Unknown documentation page in {article.Slug}: {link}");

				if (parts.Length == 2 && !ids.Contains(Uri.UnescapeDataString(parts[1])))
					throw new InvalidOperationException($"Unknown documentation anchor in {article.Slug}: {link}");
			}
	}
}
