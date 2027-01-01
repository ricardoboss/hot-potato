using Tomlyn.Serialization;

namespace HotPotato.Cli.Toolchain;

[TomlSerializable(typeof(UpdateSettings))]
internal partial class UpdateTomlContext : TomlSerializerContext;
