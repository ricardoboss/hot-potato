using Tomlyn;
using Tomlyn.Parsing;
using Tomlyn.Syntax;

namespace HotPotato.Projects;

public sealed class ToolchainDocument
{
	public ToolchainSettings? Toolchain { get; set; }

	public static ToolchainSettings? Read(string path)
	{
		try
		{
			return TomlSerializer.Deserialize(File.ReadAllText(path), ProjectTomlContext.Default.ToolchainDocument)
				?.Toolchain;
		}
		catch (TomlException exception)
		{
			throw new ProjectException($"{path}: {exception.Message}");
		}
	}

	public static void PinCli(string path, string version)
	{
		var original = File.ReadAllText(path);
		var settings = TomlSerializer.Deserialize(original, ProjectTomlContext.Default.ToolchainDocument)?.Toolchain;
		if (settings?.Cli is not null)
			throw new ProjectException("The CLI version is already pinned.");

		var document = SyntaxParser.ParseStrict(original.EndsWith('\n') ? original : original + "\n", path);
		var entry = new KeyValueSyntax("cli", new StringValueSyntax(version));
		if (document.KeyValues.FirstOrDefault(item => PackageEditor.Segments(item.Key) is ["toolchain"])?.Value
		    is InlineTableSyntax inline)
		{
			if (inline.Items.LastOrDefault() is { Comma: null, } previous)
				previous.Comma = new(TokenKind.Comma, ",");

			entry.EndOfLineToken = null;
			_ = entry.AddLeadingWhitespace();
			inline.Items.Add(new(entry));
			var rollForward = inline.Items.Select(item => item.KeyValue)
				.FirstOrDefault(item => PackageEditor.Segments(item?.Key) is ["roll-forward"]);
			if (rollForward is not null)
				rollForward.Value = new StringValueSyntax("disable");
		}
		else if (document.KeyValues.Any(item => PackageEditor.Segments(item.Key) is ["toolchain", ..]))
		{
			entry.Key = new("toolchain", "cli");
			document.KeyValues.Add(entry);
			var rollForward = document.KeyValues.FirstOrDefault(item =>
				PackageEditor.Segments(item.Key) is ["toolchain", "roll-forward"]);
			if (rollForward is not null)
				rollForward.Value = new StringValueSyntax("disable");
		}
		else
		{
			var table = document.Tables.OfType<TableSyntax>().FirstOrDefault(item =>
				PackageEditor.Segments(item.Name) is ["toolchain"]);
			if (table is null)
			{
				table = new("toolchain");
				_ = table.AddLeadingTriviaNewLine();
				document.Tables.Add(table);
			}

			table.Items.Add(entry);
			var rollForward = table.Items.OfType<KeyValueSyntax>().FirstOrDefault(item =>
				PackageEditor.Segments(item.Key) is ["roll-forward"]);
			if (rollForward is not null)
				rollForward.Value = new StringValueSyntax("disable");
		}

		var changed = document.ToString();
		var pinned = TomlSerializer.Deserialize(changed, ProjectTomlContext.Default.ToolchainDocument)?.Toolchain;
		if (pinned?.Cli != version || pinned.RollForward is not (null or "disable"))
			throw new ProjectException("Could not pin the CLI without changing unrelated project configuration.");

		if (File.ReadAllText(path) != original)
			throw new ProjectException("Project manifest changed while selecting its CLI. Retry the command.");

		PackageEditor.WriteManifest(path, changed);
	}
}
