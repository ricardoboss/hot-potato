using HotPotato.Cli;
using System.Text;

Console.OutputEncoding = Encoding.UTF8;

return CliApplication.Create().Parse(args).Invoke();
