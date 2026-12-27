using HotPotato.Bytecode;
using HotPotato.Compiler;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace HotPotato.Playground.Components;

public sealed partial class Editor
{
	[Parameter]
	public string Source { get; set; } = "";

	[Parameter]
	public string Function { get; set; } = "";

	[Parameter]
	public string Arguments { get; set; } = "";

	private string source = "";
	private string function = "";
	private string arguments = "";
	private string output = "Ready.";
	private bool failed;
	private bool running;
	private IJSObjectReference? module;

	protected override void OnInitialized() => Reset();

	private void Reset()
	{
		source = Source;
		function = Function;
		arguments = Arguments;
		failed = false;
		output = "Ready.";
	}

	private async Task RunAsync()
	{
		running = true;
		failed = false;
		output = "Compiling…";

		try
		{
			if (source.Length > 32 * 1024)
				throw new InvalidOperationException("Source is too large for the playground.");

			var compilation = new CompilerService().Compile(source, "Program.hp");
			if (compilation.Program is not { } program)
			{
				failed = true;
				output = string.Join('\n', compilation.Diagnostics.Select(item =>
					$"{item.Code} ({item.Span.Line}:{item.Span.Column}): {item.Message}"));

				return;
			}

			var image = BytecodeEmitter.Emit(program).Bytes;
			var fields = arguments.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
			module ??= await JS.InvokeAsync<IJSObjectReference>("import", "./vm-bridge.js");
			var value = await module.InvokeAsync<string>("run", image, string.Join('\0', [function.Trim(), ..fields]));
			output = value.Length == 0 ? "(void)" : value;
		}
		catch (Exception exception) when (exception is JSException or InvalidOperationException or OverflowException)
		{
			failed = true;
			output = exception.Message;
		}
		finally
		{
			running = false;
		}
	}

	public async ValueTask DisposeAsync()
	{
		if (module is not null)
			await module.DisposeAsync();
	}
}
