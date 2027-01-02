using System.Text.Json;
using System.Text.Json.Serialization;

namespace Rask.Values;

/// <summary>
///     How System.Text.Json writes and reads a value named by its ISO code — a <see cref="Country" />, a
///     <see cref="Currency" />: as the code, <c>"HU"</c>, as a column stores it and a dictionary keys it. A code there is
///     no such value of is refused as the value's own refusal (a 422 under the member), and the object an earlier Rask
///     wrote, <c>{"Code":"HU"}</c>, is still read.
/// </summary>
/// <typeparam name="T">The value.</typeparam>
internal abstract class IsoCodeJson<T> : JsonConverter<T>
    where T : class
{
    /// <inheritdoc />
    public sealed override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        Named(reader.TokenType == JsonTokenType.StartObject ? OldObject(ref reader) : Text(ref reader), options);

    /// <inheritdoc />
    public sealed override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(value);
        writer.WriteStringValue(CodeOf(value));
    }

    /// <inheritdoc />
    public sealed override T ReadAsPropertyName(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        Named(reader.GetString(), options);

    /// <inheritdoc />
    public sealed override void WriteAsPropertyName(Utf8JsonWriter writer, T value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(value);
        writer.WritePropertyName(CodeOf(value));
    }

    /// <summary>The value of <paramref name="code" />, or false when there is none.</summary>
    /// <param name="code">The code read.</param>
    /// <param name="value">The value, when there is one.</param>
    /// <returns>Whether there is one.</returns>
    protected abstract bool TryOf(string? code, out T? value);

    /// <summary>The code <paramref name="value" /> is named by.</summary>
    /// <param name="value">The value.</param>
    /// <returns>Its code.</returns>
    protected abstract string CodeOf(T value);

    /// <summary>The value's own refusal of <paramref name="code" />.</summary>
    /// <param name="code">The code there is no value of.</param>
    /// <returns>The refusal.</returns>
    protected abstract UnprocessableContent Refusal(string? code);

    private T Named(string? code, JsonSerializerOptions options) =>
        TryOf(code, out var value) ? value! : throw new RefusedJsonValueException(Refusal(code), options);

    private static string Text(ref Utf8JsonReader reader) =>
        reader.TokenType == JsonTokenType.String
            ? reader.GetString()!
            : throw new JsonException($"A {typeof(T).Name} is written as its code, a string; the JSON holds a {reader.TokenType}.");

    // `{"Code":"HU"}`: the shape System.Text.Json wrote before this converter, kept readable for what was stored in it.
    private static string? OldObject(ref Utf8JsonReader reader)
    {
        string? code = null;
        while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
        {
            var name = reader.GetString();
            reader.Read();
            if (string.Equals(name, "Code", StringComparison.OrdinalIgnoreCase) && reader.TokenType == JsonTokenType.String)
            {
                code = reader.GetString();
            }
            else
            {
                reader.Skip();
            }
        }

        return code;
    }
}
