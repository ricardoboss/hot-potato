namespace HotPotato.Website.Content;

public sealed record Article(
	string Slug,
	string Title,
	string Description,
	string Markdown,
	string Html,
	IReadOnlyList<Heading> Headings,
	IReadOnlyList<RunnableSample> Samples)
{
	public bool HasPlayground => Samples.Count > 0;
}
