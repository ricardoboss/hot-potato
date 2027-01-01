using System.Text.Json.Serialization;

namespace HotPotato.Cli.Toolchain;

[JsonSerializable(typeof(UpdateCache))]
internal partial class UpdateJsonContext : JsonSerializerContext;
