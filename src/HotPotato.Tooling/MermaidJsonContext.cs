using System.Text.Json.Serialization;

namespace HotPotato.Tooling;

[JsonSerializable(typeof(MermaidDocument))]
internal sealed partial class MermaidJsonContext : JsonSerializerContext;
