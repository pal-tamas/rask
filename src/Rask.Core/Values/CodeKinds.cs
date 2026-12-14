using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

namespace Rask.Values;

/// <summary>
///     Every <see cref="Code" /> and <see cref="Code{TValue}" /> type, by its type: each one's generated
///     <see cref="CodeSet{TCode, TValue}" /> adds itself as the type is first used, with no reflection over its members.
/// </summary>
internal static class CodeKinds
{
    private static readonly ConcurrentDictionary<Type, ICodeKind> Kinds = new();

    /// <summary>Whether <paramref name="type" /> is a code.</summary>
    /// <param name="type">The type.</param>
    /// <returns>True for a code.</returns>
    public static bool Is(Type type) => typeof(ICode).IsAssignableFrom(type) && !type.IsAbstract;

    /// <summary>
    ///     The code <paramref name="type" /> is, or null for any other type. A code not used yet is made to list itself
    ///     first: its static constructor runs, which makes its set.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns>The code, or null.</returns>
    [UnconditionalSuppressMessage("Trimming", "IL2059",
        Justification = "A code is a type a mapped column, a bound member or a wire holds, so it is kept, and its static " +
                        "constructor with it: the values it runs are the static fields the code's members read.")]
    public static ICodeKind? Of(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        if (!Is(type))
        {
            return null;
        }

        if (Kinds.TryGetValue(type, out var kind))
        {
            return kind;
        }

        RuntimeHelpers.RunClassConstructor(type.TypeHandle);
        return Kinds.TryGetValue(type, out kind) ? kind : null;
    }

    /// <summary>Whether <paramref name="type" /> is a code, and which.</summary>
    /// <param name="type">The type.</param>
    /// <param name="kind">The code.</param>
    /// <returns>True for a code.</returns>
    public static bool TryOf(Type type, [NotNullWhen(true)] out ICodeKind? kind)
    {
        kind = Of(type);
        return kind is not null;
    }

    /// <summary>Adds <paramref name="kind" />, the set of <paramref name="type" />.</summary>
    /// <param name="type">The code.</param>
    /// <param name="kind">Its set.</param>
    public static void Add(Type type, ICodeKind kind) => Kinds[type] = kind;
}
