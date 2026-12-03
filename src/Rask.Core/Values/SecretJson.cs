using System.ComponentModel;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Rask.Values;

/// <summary>
///     Writes a <see cref="Secret" /> or a <see cref="SecretHash" /> as the mask and refuses to read one: neither travels
///     as JSON — not in an API response, a log's structured payload, a job's stored command or a cache entry. The
///     generated half of each one names it; not an API to write against.
/// </summary>
/// <typeparam name="T">The secret.</typeparam>
[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class SecretJson<T> : JsonConverter<T>
    where T : Value
{
    // The mask as a JSON string, written raw: the serializer's default encoder would escape each bullet to \u2022.
    private const string MaskJson = "\"" + Secret.Masked + "\"";

    /// <inheritdoc />
    public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        throw new JsonException(
            $"A {typeof(T).Name} is never read from JSON: take the key as text and make it where it is used, with {typeof(T).Name}.Create(text).");

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteRawValue(MaskJson, skipInputValidation: true);
    }
}
