using HotPotato.Bytecode;
using HotPotato.Compiler;
using HotPotato.Grammar;
using HotPotato.Syntax;
using HotPotato.Tooling;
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

	[Parameter]
	public bool ShowControlsByDefault { get; set; }

	[Parameter]
	public string? InitialSource { get; set; }

	[Parameter]
	public string? InitialFunction { get; set; }

	[Parameter]
	public string? InitialArguments { get; set; }

	private string source = "";
	private string highlighted = "";
	private string function = "";
	private string arguments = "";
	private string output = "Ready.";
	private bool failed;
	private bool running;
	private bool expanded;
	private bool consoleVisible;
	private CancellationTokenSource? validation;
	private IJSObjectReference? module;
	private IJSObjectReference? editorModule;
	private DotNetObjectReference<Editor>? editorReference;
	private ElementReference editorHost;
	private bool monacoActive;

	private string SourceContent
	{
		get => source;
		set
		{
			source = value;
			if (!monacoActive)
				highlighted = HtmlSyntaxHighlighter.Render(value);
		}
	}

	protected override void OnInitialized()
	{
		expanded = ShowControlsByDefault;
		ResetSource();
		if (InitialSource is not null && InitialSource.Length <= 32 * 1024)
			SourceContent = InitialSource;

		function = InitialFunction ?? function;
		arguments = InitialArguments ?? arguments;
	}

	protected override async Task OnAfterRenderAsync(bool firstRender)
	{
		if (!firstRender)
			return;

		try
		{
			editorModule = await Js.InvokeAsync<IJSObjectReference>("import", "./monaco-editor.js");
			editorReference = DotNetObjectReference.Create(this);
			var keywords = Enumerable.Range(1, (int)SyntaxTokenKind.Whitespace)
				.Select(HotPotatoLexer.DefaultVocabulary.GetLiteralName)
				.Where(name => name is { Length: > 2 } && char.IsLetter(name[1]))
				.Select(name => name![1..^1])
				.ToArray();
			monacoActive = await editorModule.InvokeAsync<bool>("create",
				editorHost,
				editorReference,
				source,
				keywords,
				ShowControlsByDefault);
		}
		catch (JSException)
		{
			monacoActive = false;
		}

		if (monacoActive)
		{
			StateHasChanged();
			await UpdateHighlighting();
		}
	}

	private async Task SyncEditor(string identifier, params object?[] args)
	{
		try
		{
			if (editorModule is not null)
				await editorModule.InvokeVoidAsync(identifier, args);
		}
		catch (JSException)
		{
			monacoActive = false;
			highlighted = HtmlSyntaxHighlighter.Render(source);
			StateHasChanged();
		}
	}

	[JSInvokable]
	public async Task SourceChanged(string value)
	{
		SourceContent = value;
		var task = ValidateAsync();
		await UpdateHighlighting();
		StateHasChanged();
		await task;
		StateHasChanged();
	}

	private async Task UpdateHighlighting()
	{
		if (!monacoActive || editorModule is null || source.Length > 32 * 1024)
			return;

		var tokens = new HotPotatoParserService().Tokenize(source)
			.Tokens
			.Where(token => token.Span.Length > 0 && token.Kind != SyntaxTokenKind.Eof)
			.Select(token => new[]
			{
				token.Span.Start.ToString(), token.Span.Length.ToString(),
				SyntaxHighlighting.Classify(token).ToString().ToLowerInvariant(),
			})
			.ToArray();
		await SyncEditor("highlight", editorHost, source, tokens);
	}

	private async Task UpdateMarkers(CompilationResult compilation)
	{
		if (!monacoActive || editorModule is null || source.Length > 32 * 1024)
			return;

		var markers = compilation.Diagnostics.Select(item => new[]
			{
				item.Span.Start.ToString(), item.Span.Length.ToString(), item.Code, item.Message,
			})
			.ToArray();
		await SyncEditor("markers", editorHost, source, markers);
	}

	private async Task Reset()
	{
		ResetSource();

		if (monacoActive && editorModule is not null)
		{
			await SyncEditor("reset", editorHost, source);
			await UpdateHighlighting();
		}
	}

	private void ResetSource()
	{
		CancelValidation();
		SourceContent = Source;
		function = Function;
		arguments = Arguments;
		failed = false;
		output = "Ready.";
		consoleVisible = expanded;
	}

	private void Collapse()
	{
		CancelValidation();
		expanded = false;
		consoleVisible = false;
	}

	private void CancelValidation()
	{
		validation?.Cancel();
		validation?.Dispose();
		validation = null;
	}

	private async Task ValidateAsync()
	{
		CancelValidation();
		validation = new();
		var token = validation.Token;
		consoleVisible = true;
		output = "Checking…";
		failed = false;

		try
		{
			await Task.Delay(350, token);

			if (source.Length > 32 * 1024)
				throw new InvalidOperationException("Source is too large for the playground.");

			var compilation = new CompilerService().Compile(source, "Program.hp");
			failed = !compilation.Succeeded;
			output = failed ? Diagnostics(compilation) : "No diagnostics.";
			await UpdateMarkers(compilation);
		}
		catch (OperationCanceledException) when (token.IsCancellationRequested)
		{
			// A newer edit, run or reset owns the console now.
		}
		catch (Exception exception) when (exception is InvalidOperationException or OverflowException)
		{
			failed = true;
			output = exception.Message;
		}
	}

	private async Task RunAsync()
	{
		CancelValidation();
		expanded = true;
		consoleVisible = true;
		running = true;
		failed = false;
		output = "Compiling…";
		await SyncEditor("setReadOnly", editorHost, true);

		try
		{
			if (source.Length > 32 * 1024)
				throw new InvalidOperationException("Source is too large for the playground.");

			var compilation = new CompilerService().Compile(source, "Program.hp");
			await UpdateMarkers(compilation);

			if (compilation.Program is not { } program)
			{
				failed = true;
				output = Diagnostics(compilation);

				return;
			}

			var image = BytecodeEmitter.Emit(program).Bytes;
			var fields = arguments.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
			module ??= await Js.InvokeAsync<IJSObjectReference>("import", "./vm-bridge.js");
			var value = await module.InvokeAsync<string>("run", image, string.Join('\0', [function.Trim(), .. fields]));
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
			await SyncEditor("setReadOnly", editorHost, false);
		}
	}

	private static string Diagnostics(CompilationResult compilation) => string.Join('\n',
		compilation.Diagnostics.Select(item =>
			$"{item.Code} ({item.Span.Line}:{item.Span.Column}): {item.Message}"));

	public async ValueTask DisposeAsync()
	{
		CancelValidation();

		if (editorModule is not null)
		{
			await SyncEditor("dispose", editorHost);
			await editorModule.DisposeAsync();
		}

		editorReference?.Dispose();
		if (module is not null)
			await module.DisposeAsync();
	}
}
