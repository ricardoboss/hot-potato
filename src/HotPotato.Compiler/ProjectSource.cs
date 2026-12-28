using HotPotato.Syntax;

namespace HotPotato.Compiler;

public sealed record ProjectSource(
	SourceText Source,
	string Package,
	string Namespace,
	string RelativePath,
	IReadOnlySet<string> Dependencies);
