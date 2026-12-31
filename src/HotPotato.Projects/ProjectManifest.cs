using System.Text.RegularExpressions;
using System.Text.Json;
using HotPotato.Compiler;
using HotPotato.Compiler.Types;
using HotPotato.Syntax;
using HotPotato.Syntax.Ast;
using Microsoft.Extensions.FileSystemGlobbing;
using Semver;
using Tomlyn;

namespace HotPotato.Projects;

public sealed partial class ProjectManifest
{
	public const string FileName = "hotpotato.toml";
	public const string OverrideFileName = "hotpotato.override.toml";
	public const string LockFileName = "hotpotato.lock";

	private readonly ManifestDocument document;

	private ProjectManifest(string file, ManifestDocument document, SemVersionRange sdkRange)
	{
		File = file;
		this.document = document;
		SdkRange = sdkRange;
	}

	public string File { get; }

	public string Directory => Path.GetDirectoryName(File)!;

	public string Name => document.Project!.Name!;

	public string Version => document.Project!.Version!;

	public string Sdk => document.Project!.Sdk!;

	public string? Target => document.Project!.Target;

	internal SemVersionRange SdkRange { get; }

	public string Namespace => document.Project!.Namespace!;

	public bool IsApplication => document.Project!.Type == "application";

	public string SourceRoot => ResolveInside(Directory, document.Sources?.Root ?? "src");

	internal IReadOnlyDictionary<string, DependencySpec> Dependencies => document.Dependencies;

	public IReadOnlyDictionary<ApplicationResourceLimit, uint> ResourceLimits { get; private init; } =
		new Dictionary<ApplicationResourceLimit, uint>();

	public static bool IsProjectInput(string path) => System.IO.Directory.Exists(path) ||
	                                                  Path.GetFileName(path)
		                                                  .Equals(FileName, StringComparison.OrdinalIgnoreCase);

	public static ProjectManifest Load(string path) => Load(path, null);

	internal static ProjectManifest Load(string path, string? content, string? inferredName = null)
	{
		var file = Path.GetFullPath(System.IO.Directory.Exists(path) ? Path.Combine(path, FileName) : path);

		if (!System.IO.File.Exists(file))
			throw new ProjectException($"Project manifest not found: {file}");

		var data = Read(file, content);
		var project = data.Project ?? throw new ProjectException($"{file}: expected [project] settings.");
		project.Name ??= inferredName ?? Path.GetFileName(Path.GetDirectoryName(file));
		if (string.IsNullOrWhiteSpace(project.Name) || !IsValidPackageName(project.Name))
			throw new ProjectException($"{file}: [project].name must be a valid package name.");

		project.Namespace ??= InferNamespace(project.Name);
		if (string.IsNullOrWhiteSpace(project.Namespace) ||
		    !project.Namespace.Split('.').All(segment => Identifier().IsMatch(segment)))
			throw new ProjectException($"{file}: [project].namespace must be a valid namespace.");

		if (string.IsNullOrWhiteSpace(project.Version) ||
		    !SemVersion.TryParse(project.Version, SemVersionStyles.Strict, out _))
			throw new ProjectException($"{file}: [project].version must be a semantic version.");

		if (string.IsNullOrWhiteSpace(project.Sdk) || !SemVersionRange.TryParse(project.Sdk, out var sdkRange))
			throw new ProjectException($"{file}: [project].sdk must be a valid semantic version range.");

		foreach (var (name, spec) in data.Dependencies)
			ValidateDependency(file, name, spec);

		var limits = new Dictionary<ApplicationResourceLimit, uint>();
		var manifest = new ProjectManifest(file, data, sdkRange)
		{
			ResourceLimits = limits,
		};
		_ = manifest.SourceRoot;
		project.Type ??= manifest.HasEntryPoint() ? "application" : "library";
		if (project.Type is not ("application" or "library"))
			throw new ProjectException($"{file}: [project].type must be application or library.");

		if (data.Limits.Count != 0 && project.Type != "application")
			throw new ProjectException($"{file}: [limits] is only supported for applications.");

		foreach (var (name, value) in data.Limits)
		{
			var limit = Enum.GetValues<ApplicationResourceLimit>()
				.FirstOrDefault(candidate =>
					JsonNamingPolicy.CamelCase.ConvertName(candidate.ToString()) == name);

			if (limit == 0 ||
			    value < 0 ||
			    value > uint.MaxValue ||
			    value == 0 &&
			    limit is ApplicationResourceLimit.Components or ApplicationResourceLimit.ComponentDepth
				    or >= ApplicationResourceLimit.Instructions)
				throw new ProjectException($"{file}: invalid application resource limit '{name}' ({value}).");

			limits.Add(limit, (uint)value);
		}

		return manifest;
	}

	internal static IReadOnlyDictionary<string, DependencySpec> LoadOverrides(string file)
	{
		if (!System.IO.File.Exists(file))
			return new Dictionary<string, DependencySpec>(StringComparer.Ordinal);

		var overrides = Read(file).Dependencies;

		foreach (var (name, spec) in overrides)
		{
			ValidateDependency(file, name, spec);

			if (spec.Path is null)
				throw new ProjectException($"{file}: override '{name}' must use a local path.");
		}

		return overrides;
	}

	private static ManifestDocument Read(string file, string? content = null)
	{
		try
		{
			return TomlSerializer.Deserialize(content ?? System.IO.File.ReadAllText(file),
				       ProjectTomlContext.Default.ManifestDocument) ??
			       throw new ProjectException($"{file}: empty manifest.");
		}
		catch (TomlException exception)
		{
			throw new ProjectException($"{file}: {exception.Message}");
		}
	}

	internal static void ValidateDependency(string file, string name, DependencySpec spec)
	{
		if (!IsValidPackageName(name) ||
		    (spec.Path is null) == (spec.Git is null) ||
		    spec.Path is not null &&
		    (string.IsNullOrWhiteSpace(spec.Path) ||
		     spec.Branch is not null ||
		     spec.Tag is not null ||
		     spec.Rev is not null ||
		     spec.Subdir is not null) ||
		    spec.Git is not null &&
		    (string.IsNullOrWhiteSpace(spec.Git) ||
		     new[]
		     {
			     spec.Branch, spec.Tag, spec.Rev
		     }.Count(value => value is not null) >
		     1 ||
		     new[]
		     {
			     spec.Branch, spec.Tag, spec.Rev
		     }.Any(value =>
			     value is not null && (value.Length == 0 || value.StartsWith('-') || value.Any(char.IsWhiteSpace)))))
			throw new ProjectException(
				$"{file}: invalid dependency '{name}'. " +
				"Specify a path or Git repository, with at most one Git reference.");
	}

	public IReadOnlyList<ProjectSource> ReadSources(
		IReadOnlySet<string> dependencies,
		IReadOnlyDictionary<string, string>? overlays = null)
	{
		var root = SourceRoot;

		if (!System.IO.Directory.Exists(root))
			throw new ProjectException($"Source directory not found: {root}");

		var settings = document.Sources ?? new SourceSettings();
		var matcher = new Matcher(StringComparison.Ordinal);
		foreach (var include in settings.Include)
			matcher.AddInclude(include);
		foreach (var exclude in settings.Exclude)
			matcher.AddExclude(exclude);

		var pathComparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
		var paths = matcher.GetResultsInFullPath(root)
			.Where(path => Path.GetExtension(path) == ".hp")
			.ToHashSet(pathComparer);

		foreach (var path in overlays?.Keys ?? [])
		{
			var relative = Path.GetRelativePath(root, path);

			if (Path.IsPathRooted(relative) ||
			    relative == ".." ||
			    relative.StartsWith($"..{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
				continue;

			if (Path.GetExtension(path) == ".hp" && matcher.Match(relative).HasMatches)
				_ = paths.Add(path);
		}

		var sources = new List<ProjectSource>();

		foreach (var path in paths.Order(StringComparer.Ordinal))
		{
			var relative = Path.GetRelativePath(root, path).Replace('\\', '/');
			var segments = relative.Split('/')[..^1];

			if (!segments.All(segment => Identifier().IsMatch(segment)))
				throw new ProjectException($"{path}: source directory names must be valid namespace identifiers.");

			var ns = string.Join('.', (string[])[Namespace, .. segments]);
			var text = overlays?.TryGetValue(path, out var overlay) == true
				? overlay
				: System.IO.File.ReadAllText(path);
			sources.Add(new(new(text, path), Name, ns, relative, dependencies));
		}

		return sources;
	}

	private static string InferNamespace(string name)
	{
		var segments = name.Split(['-', '_'], StringSplitOptions.RemoveEmptyEntries);
		var result = string.Concat(segments.Select(segment => char.ToUpperInvariant(segment[0]) + segment[1..]));

		return char.IsDigit(result[0]) ? "_" + result : result;
	}

	private bool HasEntryPoint()
	{
		if (!System.IO.Directory.Exists(SourceRoot))
			return false;
		var parser = new HotPotatoParserService();
		foreach (var source in ReadSources(new HashSet<string>()))
		{
			if (!source.Source.Text.Contains("EntryPoint", StringComparison.Ordinal))
				continue;

			var parsed = parser.Parse(source.Source.Text, source.Source.Path);
			var ast = AstBuilder.Build(parsed) ?? AstBuilder.BuildRecovered(parsed);
			if (ast.Children.Any(node => node.Kind == AstKind.Function &&
			    node.Children.Where(child => child.Kind == AstKind.Attributes)
				    .SelectMany(child => child.Children).Any(attribute => attribute.Value == "EntryPoint")))
				return true;
		}

		return false;
	}

	internal static string ResolveInside(string root, string relative)
	{
		var full = Path.GetFullPath(relative, root);
		var fromRoot = Path.GetRelativePath(root, full);

		if (Path.IsPathRooted(fromRoot) ||
		    fromRoot == ".." ||
		    fromRoot.StartsWith($"..{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
			throw new ProjectException($"Path must remain within {root}: {relative}");

		return full;
	}

	internal static bool IsValidPackageName(string name) => PackageName().IsMatch(name);

	[GeneratedRegex(@"\A[a-zA-Z0-9][a-zA-Z0-9_-]*\z")]
	private static partial Regex PackageName();

	[GeneratedRegex("^[a-zA-Z_][a-zA-Z0-9_]*$")]
	private static partial Regex Identifier();
}
