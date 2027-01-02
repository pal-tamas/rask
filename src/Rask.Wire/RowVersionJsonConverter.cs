using System.Text.Json;
using System.Text.Json.Serialization;

namespace Rask.Values;

/// <summary>A <see cref="RowVersion" /> in JSON: the number it holds.</summary>
internal sealed class RowVersionJsonConverter : JsonConverter<RowVersion>
{
    public override RowVersion Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        new(reader.GetInt32());

    public override void Write(Utf8JsonWriter writer, RowVersion value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteNumberValue(value.Value);
    }
}
