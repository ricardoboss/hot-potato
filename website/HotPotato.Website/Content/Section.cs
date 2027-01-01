namespace HotPotato.Website.Content;

internal sealed record Section(string Title, string[] Pages, Section[]? Children = null)
{
	public IEnumerable<string> Slugs => Pages.Concat(Children?.SelectMany(child => child.Slugs) ?? []);
}
