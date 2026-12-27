using System.CommandLine;
using HotPotato.Tooling;
using Spectre.Console;

namespace HotPotato.Cli.Commands;

internal static class ParseCommand
{
    public static Command Create()
    {
        var file = new Argument<string>("file") { Description = "Source file" };
        var format = InspectionFormat.CreateOption();
        var command = new Command("parse", "Inspect the grammar-level syntax tree");
        command.Arguments.Add(file);
        command.Options.Add(format);
        command.SetAction(result =>
        {
            var selected = result.GetValue(format);
            if (!InspectionFormat.IsValid(selected))
                return 1;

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
