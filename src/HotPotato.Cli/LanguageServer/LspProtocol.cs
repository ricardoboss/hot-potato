namespace HotPotato.Cli.LanguageServer;

internal static class LspProtocol
{
	// JSON-RPC and language-server wire values.
	public const string JsonRpcVersion = "2.0";
	public const int MethodNotFound = -32601;
	public const int InvalidParams = -32602;
	public const int ServerNotInitialized = -32002;
	public const int SyncFull = 1;

	public const int CompletionText = 1;
	public const int CompletionFunction = 3;
	public const int CompletionField = 5;
	public const int CompletionVariable = 6;
	public const int CompletionClass = 7;
	public const int CompletionModule = 9;
	public const int CompletionProperty = 10;
	public const int CompletionEnumMember = 20;
	public const int CompletionConstant = 21;

	public const int InlayHintParameter = 2;

	public const int DiagnosticError = 1;
	public const int DiagnosticWarning = 2;
	public const int DiagnosticHint = 4;
	public const int TagUnnecessary = 1;
	public const int DefaultActiveSignature = 0;
}
