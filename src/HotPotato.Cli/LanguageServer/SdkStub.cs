using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using HotPotato.Compiler;
using HotPotato.Syntax;

namespace HotPotato.Cli.LanguageServer;

internal sealed class SdkStub(string? directory = null)
{
	private readonly string root = directory ?? Path.Combine(
		Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
		"HotPotato", "cache", "declarations");
	private static readonly string sdkVersion = typeof(CompilerService).Assembly
		.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion;
	private static readonly string versionKey = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sdkVersion)));

	public bool IsStub(string path) => Path.GetFullPath(path).StartsWith(
		root + Path.DirectorySeparatorChar,
		OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

	public (string Path, SourceSpan Span) Open(EditorDefinition definition)
	{
		var sourcePath = definition.Source.Path!.Replace('\\', '/').Split('/');
		var ns = Path.GetFileNameWithoutExtension(sourcePath[^1]);
		var segments = ns.Split('.');
		var target = sourcePath is ["sdk", "targets", var id, ..] ? id : "core";
		var project = Path.Combine(root, versionKey, target, segments[0]);
		Directory.CreateDirectory(project);
		var manifest = Path.Combine(project, "hotpotato.toml");
		var version = sdkVersion.Split('+')[0];
		WriteNew(manifest, $"""
			# Generated SDK declaration project for navigation only.
			[project]
			name = "sdk-{segments[0].ToLowerInvariant()}"
			version = "{version}"
			sdk = "{version}"
			type = "library"
			namespace = "{segments[0]}"
			""" + "\n");

		var directory = Path.Combine([project, "src", .. segments.Skip(1)]);
		Directory.CreateDirectory(directory);
		var content = DeclarationText.Stub(definition.Source, definition.Declaration)
			.Replace("// Generated SDK declaration, not application source.",
				$"// Generated SDK declaration, not application source.\n// Namespace: {ns}",
				StringComparison.Ordinal);
		var path = Path.Combine(directory, definition.Name + ".hp");
		if (File.Exists(path) && File.ReadAllText(path) != content)
		{
			// A user may have edited an old generated stub. Never overwrite their edits.
			var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(content)));
			path = Path.Combine(directory, $"{definition.Name}_{hash[..12]}.hp");
			if (File.Exists(path) && File.ReadAllText(path) != content)
				path = Path.Combine(directory, $"{definition.Name}_{Guid.NewGuid():N}.hp");
		}

		WriteNew(path, content);

		var source = new SourceText(content, path);
		var declaration = definition.Signature;
		var start = content.LastIndexOf(declaration, StringComparison.Ordinal);

		return (path, source.Span(start, declaration.Length));
	}

	private static void WriteNew(string path, string content)
	{
		if (File.Exists(path))
			return;

		try
		{
			using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
			using var writer = new StreamWriter(file, new UTF8Encoding(false));
			writer.Write(content);
		}
		catch (IOException) when (File.Exists(path))
		{
			// Another language server created the same versioned declaration project.
		}
	}
}
