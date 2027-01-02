using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace Rask.Core.Routing;

/// <summary>
///     A reflection-free, AOT-safe map from a value type to a delegate that parses a string into it
///     via <see cref="IParsable{TSelf}" />. Seeded at static-init with the BCL's <c>IParsable</c>
///     primitives; each seed is a <em>closed</em> generic instantiation the AOT compiler sees, so no
///     runtime code generation (<c>MakeGenericMethod</c>) is needed for the common case.
///     <para>
///         Custom <c>IParsable</c> value types are auto-registered for routed pages by the routes
///         generator (per <c>[RouteParam]</c>/<c>[QueryParam]</c> property); form-model custom value
///         types are registered by the app via <see cref="Forms.RaskBinding.RegisterParsable{T}" />.
///         <see cref="RouteValueParser" /> consults this registry first and only falls back to the
///         dynamic <c>MakeGenericMethod</c> path when runtime code generation is available (the Mono
///         interpreter), so an interp-free AOT build stays entirely within this registry.
///     </para>
/// </summary>
internal static class TypedParserRegistry
{
    private static readonly ConcurrentDictionary<Type, Func<string, (bool ok, object? value)>> Map = new();

    // What a [QueryParam] list of the type is read into: a T[] made without MakeArrayType, which a
    // full-AOT build cannot do for a type it did not see.
    private static readonly ConcurrentDictionary<Type, Func<int, Array>> Arrays = new();

    static TypedParserRegistry()
    {
        // Integers (incl. native-sized and 128-bit). Not BigInteger, which every browser app would download a library for:
        // a page's is registered by the routes generator, as any type of the app's own.
        Register<byte>();
        Register<sbyte>();
        Register<short>();
        Register<ushort>();
        Register<int>();
        Register<uint>();
        Register<long>();
        Register<ulong>();
        Register<nint>();
        Register<nuint>();
        Register<Int128>();
        Register<UInt128>();

        // Floating point.
        Register<Half>();
        Register<float>();
        Register<double>();
        Register<decimal>();

        // Other scalars.
        Map[typeof(bool)] = static raw => RouteBool.TryParse(raw, out var parsed) ? (true, (object?)parsed) : (false, null);
        Arrays[typeof(bool)] = static length => new bool[length];
        Arrays[typeof(string)] = static length => new string[length];
        Register<char>();
        Register<Guid>();

        // Date / time.
        Register<DateTime>();
        // A moment written with no offset (a datetime-local input, a query value) is UTC, not the server's own zone:
        // read as local it moved by however far the server stands from the writer. One that says its offset keeps it.
        Map[typeof(DateTimeOffset)] = static raw =>
            DateTimeOffset.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed)
                ? (true, (object?)parsed)
                : (false, null);
        Arrays[typeof(DateTimeOffset)] = static length => new DateTimeOffset[length];
        Register<DateOnly>();
        Register<TimeOnly>();
        Register<TimeSpan>();
    }

    /// <summary>
    ///     Registers a parser for <typeparamref name="T" />. Idempotent; the last registration for a
    ///     given type wins. Called from the routes generator's module initializer and from
    ///     <see cref="Forms.RaskBinding.RegisterParsable{T}" />.
    /// </summary>
    internal static void Register<T>() where T : IParsable<T>
    {
        Map[typeof(T)] = static raw =>
            T.TryParse(raw, CultureInfo.InvariantCulture, out var parsed)
                ? (true, (object?)parsed)
                : (false, null);
        Arrays[typeof(T)] = static length => new T[length];
    }

    /// <summary>Looks up the parser for <paramref name="type" /> (already unwrapped of nullability).</summary>
    internal static bool TryGet(Type type, [NotNullWhen(true)] out Func<string, (bool ok, object? value)>? parser) =>
        Map.TryGetValue(type, out parser);

    /// <summary>What makes a <c>T[]</c> of a given length for a registered <paramref name="type" />.</summary>
    internal static bool TryGetArray(Type type, [NotNullWhen(true)] out Func<int, Array>? array) =>
        Arrays.TryGetValue(type, out array);
}
