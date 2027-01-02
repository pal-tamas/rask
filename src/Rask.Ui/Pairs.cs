namespace Rask;

/// <summary>Attribute names and values, some always there and some only now and then.</summary>
internal static class Pairs
{
    internal static IReadOnlyDictionary<string, string?> None { get; } = new Dictionary<string, string?>(StringComparer.Ordinal);

    internal static Dictionary<string, string?> Of(params ReadOnlySpan<(string Name, string? Value)> pairs) => With(None, pairs);

    /// <summary><paramref name="pairs" />, then what the call site wrote, which wins. A name with no value to say is left out by <see cref="When" />.</summary>
    internal static Dictionary<string, string?> With(IReadOnlyDictionary<string, string?>? over, params ReadOnlySpan<(string Name, string? Value)> pairs)
    {
        var all = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var (name, value) in pairs)
        {
            if (name.Length > 0)
            {
                all[name] = value;
            }
        }

        foreach (var (name, value) in over ?? None)
        {
            all[name] = value;
        }

        return all;
    }

    /// <summary>What an element says already, and over it what the call site wrote.</summary>
    internal static Dictionary<string, string?> Over(IReadOnlyDictionary<string, string?>? over, IReadOnlyDictionary<string, string?>? said) =>
        With(over, [.. (said ?? None).Select(static pair => (pair.Key, pair.Value))]);

    internal static (string, string?) When(bool holds, string name, string? value) => holds ? (name, value) : ("", null);
}
