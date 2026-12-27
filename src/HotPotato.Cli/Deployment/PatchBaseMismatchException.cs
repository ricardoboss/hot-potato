namespace HotPotato.Cli.Deployment;

internal sealed class PatchBaseMismatchException(string message) : IOException(message);
