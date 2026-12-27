using System.CommandLine;
using HotPotato.Tooling;
using Spectre.Console;

namespace HotPotato.Cli.Commands;

internal static class ParseCommand
{
    public static Command Create()
    {
        var file = new Argument<string>("file") { Description = "Source file" };
        var format = new Option<string>("--format")
        {
            Description = "Output format: tree, mermaid, or mermaid-url",
            DefaultValueFactory = _ => "tree"
        };
        var command = new Command("parse", "Inspect the grammar-level syntax tree");
        command.Arguments.Add(file);
        command.Options.Add(format);
        command.SetAction(result =>
        {
            var selected = result.GetValue(format);
            if (selected is not ("tree" or "mermaid" or "mermaid-url"))
            {
                Console.Error.WriteLine($"Unknown output format: {selected}");
                return 1;
            }

            return InspectionCommand.Run(result.GetValue(file)!, source =>
            {
                switch (selected)
                {
                    case "tree": AnsiConsole.Write(SyntaxTreeRenderer.Render(source.Root)); break;
                    case "mermaid": Console.Write(MermaidTreeWriter.Write(source.Root)); break;
                    case "mermaid-url": Console.WriteLine(MermaidLiveUrl.Encode(MermaidTreeWriter.Write(source.Root))); break;
                }
            });
        });
        return command;
    }
}
