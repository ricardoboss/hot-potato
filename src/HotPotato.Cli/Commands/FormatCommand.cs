using System.CommandLine;
using HotPotato.Tooling.Formatting;

namespace HotPotato.Cli.Commands;

internal static class FormatCommand
{
    public static Command Create()
    {
        var file = new Argument<string>("file") { Description = "Source file" };
        var write = new Option<bool>("--write") { Description = "Write formatted source back to the file" };
        var check = new Option<bool>("--check") { Description = "Fail unless source is already formatted" };
        var command = new Command("format", "Normalize source whitespace and indentation");
        command.Arguments.Add(file);
        command.Options.Add(write);
        command.Options.Add(check);
        command.SetAction(result =>
        {
            var path = result.GetValue(file)!;
            var shouldWrite = result.GetValue(write);
            var shouldCheck = result.GetValue(check);
            if (shouldWrite && shouldCheck)
            {
                Console.Error.WriteLine("--write and --check are mutually exclusive.");
                return 1;
            }

            var exitCode = 0;
            var parseExit = InspectionCommand.Run(path, source =>
            {
                if (!source.Succeeded)
                    return;
                if (SourceFormatter.Format(source) is not { } formatted)
                {
                    Console.Error.WriteLine("Formatting would change source tokens; no changes made.");
                    exitCode = 1;
                    return;
                }
                if (shouldCheck)
                {
                    if (formatted != source.Source.Text)
                    {
                        Console.Error.WriteLine($"Needs formatting: {path}");
                        exitCode = 1;
                    }
                    return;
                }
                if (shouldWrite)
                {
                    if (formatted != source.Source.Text)
                        File.WriteAllText(path, formatted);
                    return;
                }
                Console.Write(formatted);
            });
            return parseExit != 0 ? parseExit : exitCode;
        });
        return command;
    }
}
