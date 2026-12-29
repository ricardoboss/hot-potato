namespace HotPotato.Cli.Deployment;

internal sealed class RestartRequiredException(string message) : IOException(message);
