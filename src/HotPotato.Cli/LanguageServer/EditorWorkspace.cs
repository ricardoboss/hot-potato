using HotPotato.Compiler;
using HotPotato.Compiler.Caching;
using HotPotato.Projects;
using HotPotato.Syntax;
using HotPotato.Syntax.Ast;
using HotPotato.Tooling;

namespace HotPotato.Cli.LanguageServer;

internal sealed class EditorWorkspace(SdkStub? stubCache = null)
{
	private readonly SdkStub stubs = stubCache ?? new();
	private static readonly StringComparer paths =
		OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
	private readonly Dictionary<string, OpenDocument> documents = new(paths);
	private readonly ProjectResolver resolver = new();
	private readonly CompilerService compiler = new();
	private readonly Dictionary<string, CompilationCache> caches = new(paths);
	private readonly Dictionary<string, IReadOnlyList<EditorFunctionEffect>> effects = new(paths);

	public IReadOnlyCollection<OpenDocument> Documents => documents.Values;

	public OpenDocument? Find(string uri) => documents.GetValueOrDefault(FilePath(uri));

	public void Open(string uri, string text, int version)
	{
		var path = FilePath(uri);
		documents[path] = new(uri, path, text, version);
	}

	public void Change(string uri, string text, int version)
	{
		var path = FilePath(uri);
		if (documents.TryGetValue(path, out var existing) && version > existing.Version)
			documents[path] = existing with
			{
				Text = text,
				Version = version,
			};
	}

	public void Close(string uri) => _ = documents.Remove(FilePath(uri));

	public IEnumerable<(OpenDocument Document, IReadOnlyList<SyntaxDiagnostic> Diagnostics)> Diagnostics()
	{
		effects.Clear();
		foreach (var stub in documents.Values.Where(document => stubs.IsStub(document.Path)))
			yield return (stub, []);

		var groups = documents.Values.Where(document => !stubs.IsStub(document.Path)).GroupBy(ProjectDirectory, paths);
		var projectDiagnostics = new Dictionary<string, IReadOnlyList<SyntaxDiagnostic>>(paths);

		foreach (var group in groups)
		{
			if (group.Key is null)
			{
				foreach (var document in group)
				{
					var result = compiler.Compile(document.Text, document.Path, reportEditorHints: true);
					effects[document.Path] = result.Effects;
					yield return (document, [.. result.Diagnostics, .. DocumentationDiagnostics(document)]);
				}

				continue;
			}

			var errors = AnalyzeProject(group.Key, [.. group]);
			projectDiagnostics[group.Key] = errors;

			foreach (var document in group)
				yield return (document,
					[.. errors.Where(diagnostic => paths.Equals(diagnostic.Span.Path, document.Path)),
						.. DocumentationDiagnostics(document)]);
		}

		foreach (var key in caches.Keys.Where(key => !projectDiagnostics.ContainsKey(key)).ToArray())
			_ = caches.Remove(key);
	}

	private IReadOnlyList<SyntaxDiagnostic> AnalyzeProject(string directory, IReadOnlyList<OpenDocument> open)
	{
		try
		{
			var graph = resolver.ReadSnapshot(directory);
			var sources = Sources(graph);
			var result = CompileProject(graph, sources);
			effects[directory] = result.Effects;
			var diagnostics = result.Diagnostics.ToList();
			foreach (var document in open)
				if (!sources.Any(source => paths.Equals(source.Source.Path, document.Path)))
					diagnostics.Add(new("HPProject",
						"File is excluded from the project source rules.",
						document.Source.Span(0, 0)));

			return diagnostics;
		}
		catch (Exception exception) when (exception is ProjectException or IOException or UnauthorizedAccessException)
		{
			return
			[
				.. open.Select(document => new SyntaxDiagnostic("HPProject",
					exception.Message,
					document.Source.Span(0, 0))),
			];
		}
	}

	private CompilationResult CompileProject(ProjectGraph graph, IReadOnlyList<ProjectSource> sources)
	{
		if (!caches.TryGetValue(graph.Root.Directory, out var cache))
			caches.Add(graph.Root.Directory, cache = new());

		return new CompilerService(graph.ResolveTarget(), graph.Sdk)
			.Compile(sources, graph.Root.ResourceLimits, cache, reportEditorHints: true);
	}

	public IReadOnlyList<(SourceText Source, SyntaxDiagnostic Diagnostic)>? ProjectFixDiagnostics(OpenDocument document)
	{
		try
		{
			if (Graph(document) is not { } graph)
				return null;

			var sources = Sources(graph);
			var rootSources = sources.Where(source => source.Package == graph.Root.Name && source.Source.Path is not null)
				.ToDictionary(source => source.Source.Path!, source => source.Source, paths);
			if (!rootSources.ContainsKey(document.Path))
				return null;

			return
			[
				.. CompileProject(graph, sources).Diagnostics
					.Where(diagnostic => diagnostic.Span.Path is { } path && rootSources.ContainsKey(path))
					.Select(diagnostic => (rootSources[diagnostic.Span.Path!], diagnostic)),
			];
		}
		catch (Exception exception) when (exception is ProjectException or IOException or UnauthorizedAccessException)
		{
			return null;
		}
	}

	public IReadOnlyList<CompletionSymbol> Complete(OpenDocument document, int offset) =>
		Analyze(document, (service, sources, path) => service.Complete(sources, path, offset));

	public IReadOnlyList<CompletionSymbol> SuggestImports(OpenDocument document, SourceSpan span) =>
		Analyze(document, (service, sources, path) => service.SuggestTypeImports(sources, path, span));

	public IReadOnlyList<CompletionSymbol> Inspect(OpenDocument document, int offset) =>
		Analyze(document, (service, sources, path) => service.InspectSymbol(sources, path, offset));

	public IReadOnlyList<EditorReference> References(OpenDocument document, int offset, bool includeDeclaration) =>
		Analyze(document, (service, sources, path) => service.FindReferences(sources, path, offset, includeDeclaration));

	public IReadOnlyList<EditorReference> Rename(OpenDocument document, int offset, string newName) =>
		Analyze(document, (service, sources, path) => service.RenameReferences(sources, path, offset, newName));

	public IReadOnlyList<EditorFunctionEffect> FunctionEffects(OpenDocument document) =>
		effects.GetValueOrDefault(ProjectDirectory(document) ?? document.Path) ?? [];

	public IReadOnlyList<EditorInlayHint> InlayHints(OpenDocument document) =>
		Analyze(document, (service, sources, path) => service.InlayHints(sources, path));

	public IReadOnlyList<EditorSignature> Signatures(OpenDocument document, int offset) =>
		Analyze(document, (service, sources, path) => service.SignatureHelp(sources, path, offset));

	public IReadOnlyList<EditorDefinition> ResolveDefinition(OpenDocument document, SourceSpan span) =>
		Analyze(document, (service, sources, _) => service.ResolveEditorDefinition(sources, span));

	public IReadOnlyList<(AstNode Declaration, SourceSpan Comment, string Markdown,
		IReadOnlyDictionary<string, SourceSpan?> References)> Documentation(OpenDocument document, string? sourcePath = null) =>
		Analyze(document, (service, sources, path) => service.ResolveDocumentationReferences(
			sources, sourcePath ?? path, markdown => new DocumentationMarkdown(markdown).References));

	private IReadOnlyList<T> Analyze<T>(
		OpenDocument document,
		Func<CompilerService, IReadOnlyList<ProjectSource>, string, IReadOnlyList<T>> analyze)
	{
		try
		{
			var graph = Graph(document);

			if (graph is null)
			{
				ProjectSource source = new(document.Source,
					"standalone",
					"Standalone",
					Path.GetFileName(document.Path),
					new HashSet<string>());

				return analyze(compiler, [source], document.Path);
			}

			var sources = Sources(graph);
			var path = sources.FirstOrDefault(source => paths.Equals(source.Source.Path, document.Path))?.Source.Path;

			return path is null ? [] : analyze(new(graph.ResolveTarget(), graph.Sdk), sources, path);
		}
		catch (Exception exception) when (exception is ProjectException or IOException or UnauthorizedAccessException)
		{
			return [];
		}
	}

	private IEnumerable<SyntaxDiagnostic> DocumentationDiagnostics(OpenDocument document)
	{
		if (!document.Text.Contains("///", StringComparison.Ordinal))
			yield break;

		foreach (var entry in Documentation(document))
		foreach (var (name, location) in entry.References)
			if (location is null)
				yield return new("HPDocReference",
					$"Unresolved documentation reference '[{name}]'.", entry.Comment) { IsWarning = true, };
	}

	private IReadOnlyList<ProjectSource> Sources(ProjectGraph graph) =>
		graph.ReadSources(documents.ToDictionary(pair => pair.Key, pair => pair.Value.Text, paths));

	public string? NamespaceDocumentation(OpenDocument document, string name)
	{
		try
		{
			var graph = Graph(document);
			var sdk = (graph?.Sdk ?? SdkSnapshot.Bundled).NamespaceDocumentation(name);
			if (graph is null)
				return sdk;

			var root = graph.Projects.First(project => project.Manifest.Name == graph.Root.Name);
			var candidates = new List<string>();
			if (!string.IsNullOrWhiteSpace(sdk))
				candidates.Add(sdk);

			foreach (var project in graph.Projects.Where(project =>
				         project == root || root.Dependencies.Contains(project.Manifest.Name)))
			{
				var manifest = project.Manifest;
				var prefix = manifest.Namespace;
				if (name != prefix && !name.StartsWith(prefix + ".", StringComparison.Ordinal) &&
				    !prefix.StartsWith(name + ".", StringComparison.Ordinal))
					continue;

				var projectText = name == prefix ? DocumentationFiles.ReadProject(manifest.Directory) : null;
				var namespaceText = DocumentationFiles.ReadNamespace(manifest.SourceRoot, prefix, name);
				var text = string.Join("\n\n", new[] { projectText, namespaceText, }
					.Where(part => !string.IsNullOrWhiteSpace(part)).Distinct(StringComparer.Ordinal));
				if (text.Length > 0)
					candidates.Add(text);
			}

			return candidates is [var match] ? match : null;
		}
		catch (Exception exception) when (exception is ProjectException or IOException or UnauthorizedAccessException)
		{
			return null;
		}
	}

	public SdkSnapshot Sdk(OpenDocument document) => Graph(document)?.Sdk ?? SdkSnapshot.Bundled;

	private ProjectGraph? Graph(OpenDocument document) =>
		ProjectDirectory(document) is { } directory ? resolver.ReadSnapshot(directory) : null;

	private static string? ProjectDirectory(OpenDocument document)
	{
		for (var directory = Path.GetDirectoryName(document.Path);
		     directory is not null;
		     directory = Path.GetDirectoryName(directory))
			if (File.Exists(Path.Combine(directory, ProjectManifest.FileName)))
				return directory;

		return null;
	}

	private static string FilePath(string uri)
	{
		if (!Uri.TryCreate(uri, UriKind.Absolute, out var value) || !value.IsFile)
			throw new ArgumentException("Only file documents are supported.", nameof(uri));

		return Path.GetFullPath(value.LocalPath);
	}
}
