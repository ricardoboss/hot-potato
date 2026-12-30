using System.Text.Json;

namespace HotPotato.Cli.LanguageServer.Protocol;

internal sealed record RpcErrorResponse(JsonElement Id, RpcError Error)
{
	public string Jsonrpc => LspProtocol.JsonRpcVersion;
}
