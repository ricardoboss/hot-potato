using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace HotPotato.Cli.LanguageServer.Protocol;

[JsonSourceGenerationOptions(
	PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
	DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
	RespectRequiredConstructorParameters = true)]
[JsonSerializable(typeof(RpcRequest))]
[JsonSerializable(typeof(RpcErrorResponse))]
[JsonSerializable(typeof(RpcNotification<LspPublishDiagnosticsParams>))]
[JsonSerializable(typeof(RpcResponse<string>))]
[JsonSerializable(typeof(RpcResponse<LspInitializeResult>))]
[JsonSerializable(typeof(RpcResponse<LspCompletionItem[]>))]
[JsonSerializable(typeof(RpcResponse<LspCodeAction[]>))]
[JsonSerializable(typeof(RpcResponse<LspLocation>))]
[JsonSerializable(typeof(RpcResponse<LspLocation[]>))]
[JsonSerializable(typeof(RpcResponse<LspWorkspaceEdit>))]
[JsonSerializable(typeof(RpcResponse<LspHover>))]
[JsonSerializable(typeof(RpcResponse<LspSignatureHelp>))]
[JsonSerializable(typeof(RpcResponse<LspInlayHint[]>))]
[JsonSerializable(typeof(LspInlayHintParams))]
[JsonSerializable(typeof(RpcResponse<LspDocumentSymbol[]>))]
[JsonSerializable(typeof(LspDocumentSymbolParams))]
[JsonSerializable(typeof(LspRangeFormattingParams))]
[JsonSerializable(typeof(RpcResponse<LspTextEdit[]>))]
[JsonSerializable(typeof(LspDidOpenParams))]
[JsonSerializable(typeof(LspDidChangeParams))]
[JsonSerializable(typeof(LspDidCloseParams))]
[JsonSerializable(typeof(LspPositionParams))]
[JsonSerializable(typeof(LspReferenceParams))]
[JsonSerializable(typeof(LspRenameParams))]
[JsonSerializable(typeof(LspCodeActionParams))]
internal sealed partial class LspJsonContext : JsonSerializerContext
{
	public static JsonTypeInfo<T> Type<T>() =>
		(JsonTypeInfo<T>)(Default.GetTypeInfo(typeof(T)) ??
		                  throw new InvalidOperationException($"Missing generated LSP metadata for {typeof(T).Name}."));
}
