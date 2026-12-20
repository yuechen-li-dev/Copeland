using System.Text.Json.Serialization;

namespace TinyFarm.Core;

[JsonSourceGenerationOptions(UseStringEnumConverter = true)]
[JsonSerializable(typeof(TinyFarmSliceState))]
[JsonSerializable(typeof(GiantCare))]
[JsonSerializable(typeof(GiantSpecimen))]
internal partial class TinyFarmSliceJsonContext : JsonSerializerContext;
