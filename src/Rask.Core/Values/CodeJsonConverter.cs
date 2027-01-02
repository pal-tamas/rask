using System.ComponentModel;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Rask.Values;

/// <summary>
///     How System.Text.Json writes and reads a <see cref="Code" /> or <see cref="Code{TValue}" />: as the value it stores,
///     <c>1</c> or <c>"H"</c>, as a column holds it and Rask's own wires carry it. The code generator puts it on each code,
///     through a nested subclass; not an API to write against.
/// </summary>
/// <remarks>
///     A value the code does not declare is read as one that is not <see cref="ICode.IsKnown" />, never refused here: a
///     save refuses it where it is newly written.
/// </remarks>
/// <typeparam name="TCode">The code.</typeparam>
/// <typeparam name="TValue">What it is stored as.</typeparam>
[EditorBrowsable(EditorBrowsableState.Never)]
public abstract class CodeJsonConverter<TCode, TValue> : JsonConverter<TCode>
    where TCode : Code<TValue>
    where TValue : notnull
{
    private readonly CodeSet<TCode, TValue> _set;

    /// <summary>Reads through <paramref name="set" />.</summary>
    /// <param name="set">The code's values.</param>
    protected CodeJsonConverter(CodeSet<TCode, TValue> set)
    {
        ArgumentNullException.ThrowIfNull(set);
        _set = set;
    }

    /// <inheritdoc />
    public sealed override TCode Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        object value = typeof(TValue) == typeof(string)
            ? reader.GetString() ?? throw new JsonException($"A {typeof(TCode).Name} is never null inside: write null for none.")
            : Number(ref reader);
        return _set.Read((TValue)value);
    }

    /// <inheritdoc />
    public sealed override void Write(Utf8JsonWriter writer, TCode value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(value);

        switch (value.Value)
        {
            case string text:
                writer.WriteStringValue(text);
                break;
            case int id:
                writer.WriteNumberValue(id);
                break;
            case long whole:
                writer.WriteNumberValue(whole);
                break;
            case short small:
                writer.WriteNumberValue(small);
                break;
            case byte tiny:
                writer.WriteNumberValue(tiny);
                break;
            default:
                throw new JsonException($"{typeof(TCode).Name} is stored as {typeof(TValue).Name}, which a code is never stored as.");
        }
    }

    // The number, as the code's own type: an int, a long, a short or a byte.
    private static object Number(ref Utf8JsonReader reader)
    {
        var stored = typeof(TValue);
        if (stored == typeof(int))
        {
            return reader.GetInt32();
        }

        if (stored == typeof(long))
        {
            return reader.GetInt64();
        }

        if (stored == typeof(short))
        {
            return reader.GetInt16();
        }

        return stored == typeof(byte)
            ? reader.GetByte()
            : throw new JsonException($"{typeof(TCode).Name} is stored as {stored.Name}, which a code is never stored as.");
    }
}
