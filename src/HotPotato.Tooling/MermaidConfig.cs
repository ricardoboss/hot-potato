using System.Text.Json.Serialization;

namespace HotPotato.Tooling;

internal sealed record MermaidConfig(
	[property: JsonPropertyName("securityLevel")]
	string SecurityLevel = "strict");
