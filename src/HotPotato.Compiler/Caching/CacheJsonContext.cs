using System.Text.Json.Serialization;
using HotPotato.Compiler.Ir;

namespace HotPotato.Compiler.Caching;

[JsonSourceGenerationOptions(IncludeFields = true, GenerationMode = JsonSourceGenerationMode.Metadata)]
[JsonSerializable(typeof(IrFunction[]))]
internal sealed partial class CacheJsonContext : JsonSerializerContext;
