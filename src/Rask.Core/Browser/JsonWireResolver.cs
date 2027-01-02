using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Rask.Core;

/// <summary>Finds the metadata of Rask's own browser values by the context each names (<see cref="JsonWireAttribute" />).</summary>
internal sealed class JsonWireResolver : IJsonTypeInfoResolver
{
    private readonly Lock _adding = new();

    // The contexts asked for so far. What a value holds (a list of its points) names none of its own and is always asked for after the value.
    private JsonSerializerContext[] _met = [];

    /// <inheritdoc />
    public JsonTypeInfo? GetTypeInfo(Type type, JsonSerializerOptions options)
    {
        var item = type;
        while ((item.IsSZArray ? item.GetElementType() : Nullable.GetUnderlyingType(item)) is { } inner)
        {
            item = inner;
        }

        if (item.GetCustomAttribute<JsonWireAttribute>() is { } wire)
        {
            Meet(wire);
        }

        foreach (IJsonTypeInfoResolver met in Volatile.Read(ref _met))
        {
            if (met.GetTypeInfo(type, options) is { } info)
            {
                return info;
            }
        }

        return null;
    }

    private void Meet(JsonWireAttribute wire)
    {
        lock (_adding)
        {
            if (!_met.Any(met => met.GetType() == wire.Context))
            {
                Volatile.Write(ref _met, [.. _met, (JsonSerializerContext)Activator.CreateInstance(wire.Context)!]);
            }
        }
    }
}
