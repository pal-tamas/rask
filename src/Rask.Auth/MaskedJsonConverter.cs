using System.Text.Json;
using System.Text.Json.Serialization;

namespace Rask.Auth;

/// <summary>
/// Writes a hashed value as the mask and refuses to read one: a hash is the server's, made from what was typed or handed
/// out, and never travels as JSON — not in an API response, a log's structured payload or a cache entry.
/// </summary>
/// <typeparam name="T">The hashed value: <see cref="PasswordHash" /> or <see cref="SecretToken" />.</typeparam>
internal sealed class MaskedJsonConverter<T> : JsonConverter<T>
    where T : class
{
    /// <summary>What a hashed value shows in place of what it holds.</summary>
    internal const string Masked = "••••";

    public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        throw new JsonException($"A {typeof(T).Name} is never read from JSON: make it from the password or the token itself.");

    public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteStringValue(Masked);
    }
}
