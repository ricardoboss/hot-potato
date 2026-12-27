using System.CommandLine;
using HotPotato.Syntax.Ast;
using HotPotato.Tooling;
using Spectre.Console;

namespace HotPotato.Cli.Commands;

internal static class AstCommand
{
    public static Command Create()
    {
        var file = new Argument<string>("file") { Description = "Source file" };
        var format = InspectionFormat.CreateOption();
        var command = new Command("ast", "Inspect the abstract syntax tree");
        command.Arguments.Add(file);
        command.Options.Add(format);
        command.SetAction(result =>
        {
            if (!InspectionFormat.IsValid(result.GetValue(format)))
                return 1;
            return InspectionCommand.Run(result.GetValue(file)!, source =>
            {
                if (AstBuilder.Build(source) is not { } ast)
                    return;
                switch (result.GetValue(format))
                {
                    case "tree": AnsiConsole.Write(AstTreeRenderer.Render(ast)); break;
                    case "mermaid": Console.Write(MermaidTreeWriter.Write(ast)); break;
                    case "mermaid-url": Console.WriteLine(MermaidLiveUrl.Encode(MermaidTreeWriter.Write(ast))); break;
                }
            });
        });
        return command;
    }
}
