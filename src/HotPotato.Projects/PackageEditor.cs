using Tomlyn;
using Tomlyn.Parsing;
using Tomlyn.Syntax;

namespace HotPotato.Projects;

public sealed class PackageEditor(ProjectResolver? resolver = null)
{
	private readonly ProjectResolver resolver = resolver ?? new();

	public void Add(string project, string name, DependencySpec dependency)
	{
		var manifest = ProjectManifest.Load(project);
		ProjectManifest.ValidateDependency(manifest.File, name, dependency);
		if (manifest.Dependencies.ContainsKey(name))
			throw new ProjectException($"Dependency '{name}' is already declared.");

		Edit(manifest, document => AddDependency(document, name, dependency));
	}

	public void Remove(string project, string name)
	{
		var manifest = ProjectManifest.Load(project);
		if (!manifest.Dependencies.ContainsKey(name))
			throw new ProjectException($"Dependency '{name}' is not declared.");

		Edit(manifest, document => RemoveDependency(document, name));
	}

	private void Edit(ProjectManifest manifest, Action<DocumentSyntax> edit)
	{
		var original = File.ReadAllText(manifest.File);
		var text = original.EndsWith('\n') ? original : original + "\n";
		DocumentSyntax document;
		try
		{
			document = SyntaxParser.ParseStrict(text, manifest.File);
		}
		catch (TomlException exception)
		{
			throw new ProjectException(exception.Message);
		}

		edit(document);
		var changed = document.ToString();
		var candidate = ProjectManifest.Load(manifest.File, changed);
		var written = false;
		try
		{
			_ = resolver.Restore(candidate, () =>
			{
				if (File.ReadAllText(manifest.File) != original)
					throw new ProjectException("Project manifest changed during package resolution. Retry the command.");

				WriteManifest(manifest.File, changed);
				written = true;
			});
		}
		catch
		{
			if (written && File.ReadAllText(manifest.File) == changed)
				WriteManifest(manifest.File, original);

			throw;
		}
	}

	private static void AddDependency(DocumentSyntax document, string name, DependencySpec dependency)
	{
		var fields = new List<KeyValueSyntax>();
		foreach (var (key, value) in new (string, string?)[]
		         {
			         ("path", dependency.Path),
			         ("git", dependency.Git),
			         ("branch", dependency.Branch),
			         ("tag", dependency.Tag),
			         ("rev", dependency.Rev),
			         ("subdir", dependency.Subdir),
		         })
			if (value is not null)
				fields.Add(new(key, new StringValueSyntax(value)) { EndOfLineToken = null, });

		var entry = new KeyValueSyntax(name, new InlineTableSyntax([.. fields]));
		if (document.KeyValues.FirstOrDefault(item => Segments(item.Key) is ["dependencies"])?.Value
		    is InlineTableSyntax inline)
		{
			if (inline.Items.LastOrDefault() is { Comma: null, } previous)
				previous.Comma = new(TokenKind.Comma, ",");

			entry.EndOfLineToken = null;
			_ = entry.AddLeadingWhitespace();
			inline.Items.Add(new(entry));

			return;
		}

		if (document.KeyValues.Any(item => Segments(item.Key) is ["dependencies", ..]))
		{
			entry.Key = new KeySyntax("dependencies", name);
			document.KeyValues.Add(entry);

			return;
		}

		var table = document.Tables.OfType<TableSyntax>().FirstOrDefault(item => Segments(item.Name) is ["dependencies"]);
		if (table is null)
		{
			table = new("dependencies");
			_ = table.AddLeadingTriviaNewLine();
			document.Tables.Add(table);
		}

		table.Items.Add(entry);
	}

	private static void RemoveDependency(DocumentSyntax document, string name)
	{
		foreach (var root in document.KeyValues.ToArray())
		{
			switch (Segments(root.Key))
			{
				case ["dependencies", var package, ..] when package == name:
					document.KeyValues.RemoveChild(root);

					break;
				case ["dependencies"] when root.Value is InlineTableSyntax inline:
					foreach (var item in inline.Items.ToArray())
						if (Segments(item.KeyValue?.Key) is [var key, ..] && key == name)
							inline.Items.RemoveChild(item);

					if (inline.Items.LastOrDefault() is { } last)
						last.Comma = null;

					break;
			}
		}

		foreach (var table in document.Tables.ToArray())
		{
			switch (Segments(table.Name))
			{
				case ["dependencies", var package, ..] when package == name:
					document.Tables.RemoveChild(table);

					break;
				case ["dependencies"]:
					foreach (var item in table.Items.ToArray())
						if (Segments(item.Key) is [var key, ..] && key == name)
							table.Items.RemoveChild(item);

					break;
			}
		}
	}

	private static string[] Segments(KeySyntax? key) =>
		key is null
			? throw new ProjectException("Invalid package manifest key.")
			: [Key(key.Key), .. key.DotKeys.Select(dot => Key(dot.Key))];

	private static string Key(BareKeyOrStringValueSyntax? key) => key switch
	{
		BareKeySyntax { Key.Text: { } text, } => text,
		StringValueSyntax { Value: { } value, } => value,
		_ => throw new ProjectException("Invalid package manifest key."),
	};

	private static void WriteManifest(string path, string content)
	{
		var temporary = $"{path}.{Guid.NewGuid():N}.tmp";
		try
		{
			File.WriteAllText(temporary, content);
			File.Move(temporary, path, overwrite: true);
		}
		finally
		{
			if (File.Exists(temporary))
				File.Delete(temporary);
		}
	}
}
