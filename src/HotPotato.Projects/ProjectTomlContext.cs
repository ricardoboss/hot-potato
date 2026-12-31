using System.Text.Json.Serialization;
using Tomlyn.Serialization;

namespace HotPotato.Projects;

[TomlSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[TomlSerializable(typeof(ManifestDocument))]
[TomlSerializable(typeof(ToolchainDocument))]
[TomlSerializable(typeof(LockDocument))]
internal partial class ProjectTomlContext : TomlSerializerContext;
