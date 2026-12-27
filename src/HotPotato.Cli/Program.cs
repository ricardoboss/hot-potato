using System.CommandLine;
using HotPotato.Cli;

return CliApplication.Create().Parse(args).Invoke();
