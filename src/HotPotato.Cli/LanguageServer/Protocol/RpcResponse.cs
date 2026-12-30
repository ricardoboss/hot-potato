using System.Text.Json;
using System.Text.Json.Serialization;

namespace HotPotato.Cli.LanguageServer.Protocol;

internal sealed record RpcResponse<T>(JsonElement Id, [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] T Result)
{
	public string Jsonrpc => LspProtocol.JsonRpcVersion;
}
