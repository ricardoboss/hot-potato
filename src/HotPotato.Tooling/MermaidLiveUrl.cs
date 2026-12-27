using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace HotPotato.Tooling;

public static class MermaidLiveUrl
{
    public static string Encode(string diagram)
    {
        var data = JsonSerializer.SerializeToUtf8Bytes(
            new MermaidDocument(diagram, new MermaidConfig(), true),
            MermaidJsonContext.Default.MermaidDocument);
        using var buffer = new MemoryStream();
        using (var compression = new ZLibStream(buffer, CompressionLevel.SmallestSize, leaveOpen: true))
            compression.Write(data);
        var encoded = Convert.ToBase64String(buffer.ToArray()).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        return "https://mermaid.live/edit#pako:" + encoded;
    }
}

internal sealed record MermaidDocument(
    [property: JsonPropertyName("code")] string Code,
    [property: JsonPropertyName("mermaid")] MermaidConfig Config,
    [property: JsonPropertyName("panZoom")] bool PanZoom);

internal sealed record MermaidConfig([property: JsonPropertyName("securityLevel")] string SecurityLevel = "strict");

[JsonSerializable(typeof(MermaidDocument))]
internal partial class MermaidJsonContext : JsonSerializerContext;
