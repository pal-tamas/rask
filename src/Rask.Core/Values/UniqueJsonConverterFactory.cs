using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Rask.Values;

/// <summary>
///     How System.Text.Json writes and reads a <see cref="Unique{T}" />: as the value it wraps — <c>"Ada"</c>, not
///     <c>{"Value":"Ada"}</c> — so a wire, a cache and an API see the value. Put on the type; not an API to write against.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class UniqueJsonConverterFactory : JsonConverterFactory
{
    /// <inheritdoc />
    public override bool CanConvert(Type typeToConvert) => ValueOf(typeToConvert) is not null;

    /// <inheritdoc />
    [UnconditionalSuppressMessage("AOT", "IL3050",
        Justification = "The converter is closed over the unique type and its value, both of which the app's own code names.")]
    [UnconditionalSuppressMessage("Trimming", "IL2055",
        Justification = "As above: the converter's own type is kept by the DynamicDependency below.")]
    [UnconditionalSuppressMessage("Trimming", "IL2071",
        Justification = "As above: a unique type's public constructor is what its own implicit conversion calls.")]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, typeof(UniqueJsonConverter<,>))]
    public override JsonConverter? CreateConverter(Type typeToConvert, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(typeToConvert);
        var value = ValueOf(typeToConvert) ?? throw new ArgumentException($"{typeToConvert.Name} is no Unique<T>.", nameof(typeToConvert));
        return (JsonConverter?)Activator.CreateInstance(typeof(UniqueJsonConverter<,>).MakeGenericType(typeToConvert, value));
    }

    // The T of the Unique<T> the type is, or derives from.
    private static Type? ValueOf(Type type)
    {
        for (var current = type; current is not null; current = current.BaseType)
        {
            if (current.IsGenericType && current.GetGenericTypeDefinition() == typeof(Unique<>))
            {
                return current.GetGenericArguments()[0];
            }
        }

        return null;
    }

    private sealed class UniqueJsonConverter<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TUnique, T>
        : JsonConverter<TUnique>
        where TUnique : Unique<T>
        where T : notnull
    {
        public override TUnique? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            var value = JsonSerializer.Deserialize(ref reader, (JsonTypeInfo<T>)options.GetTypeInfo(typeof(T)));
            return value is null ? null : (TUnique)Activator.CreateInstance(typeof(TUnique), value)!;
        }

        public override void Write(Utf8JsonWriter writer, TUnique value, JsonSerializerOptions options)
        {
            ArgumentNullException.ThrowIfNull(value);
            JsonSerializer.Serialize(writer, value.Value, (JsonTypeInfo<T>)options.GetTypeInfo(typeof(T)));
        }
    }
}
