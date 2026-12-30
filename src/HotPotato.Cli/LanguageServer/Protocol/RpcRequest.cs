using System.Text.Json;

namespace HotPotato.Cli.LanguageServer.Protocol;

internal sealed record RpcRequest(string? Method = null, JsonElement Id = default, JsonElement Params = default);
