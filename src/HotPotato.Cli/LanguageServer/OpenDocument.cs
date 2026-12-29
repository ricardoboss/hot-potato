using HotPotato.Syntax;

namespace HotPotato.Cli.LanguageServer;

internal sealed record OpenDocument(string Uri, string Path, string Text, int Version)
{
	public SourceText Source => new(Text, Path);
}
