using System.Text.Json.Serialization;

namespace HotPotato.Tooling;

internal sealed record MermaidDocument(
	[property: JsonPropertyName("code")]
	string Code,
	[property: JsonPropertyName("mermaid")]
	MermaidConfig Config,
	[property: JsonPropertyName("panZoom")]
	bool PanZoom);
