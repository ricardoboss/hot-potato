using HotPotato.Syntax;
using System.CommandLine;
using HotPotato.Tooling;
using Spectre.Console;

namespace HotPotato.Cli.Commands;

internal static class TokenCommand
{
	public static Command Create()
	{
		var file = new Argument<string>("file")
		{
			HelpName = "file",
			Description = "Source file",
		};
		file.CompletionSources.Add(CompletionSources.SourcePaths);
		var trivia = new Option<bool>("--trivia")
		{
			Description = "Include whitespace and comments",
		};
		var command = new Command("tokens", "Inspect lexer tokens");
		command.Arguments.Add(file);
		command.Options.Add(trivia);
		command.SetAction(result => InspectionCommand.RunTokens(result.GetValue(file)!,
			source =>
			{
				var table = new Table().AddColumns("Kind", "Text", "Line", "Column", "Length");
				foreach (var token in source.Tokens.Where(token => result.GetValue(trivia) || !token.IsTrivia))
					_ = table.AddRow(Markup.Escape(token.Kind.DisplayName()),
						Markup.Escape(SyntaxLabels.DisplayText(token.Text)),
						token.Span.Line.ToString(),
						token.Span.Column.ToString(),
						token.Span.Length.ToString());
				AnsiConsole.Write(table);
			}));

		return command;
	}
}
