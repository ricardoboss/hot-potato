using System.CommandLine;

namespace HotPotato.Cli.Commands;

internal static class InspectionFormat
{
    public static Option<string> CreateOption() => new("--format")
    {
        Description = "Output format: tree, mermaid, or mermaid-url",
        DefaultValueFactory = _ => "tree"
    };

    public static bool IsValid(string? format)
    {
        if (format is "tree" or "mermaid" or "mermaid-url")
            return true;
        Console.Error.WriteLine($"Unknown output format: {format}");
        return false;
    }
}
