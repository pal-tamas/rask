using System.Collections.Frozen;

namespace Rask.Values;

/// <summary>
///     What the app's configuration says of a stored file type (<see cref="StoredFile{TSelf}" />) — <c>Rask:Uploads:InvoiceScan:MaxSize</c> and
///     <c>:Types</c> — over what the type declares: bound once as the host starts (Rask.Server reads the
///     section), and asked each time one is made. A value object nothing is configured for keeps what it declares.
/// </summary>
/// <remarks>Keyed by the value object's type name, as the configuration names it, in any case.</remarks>
internal static class UploadLimits
{
    private static FrozenDictionary<string, Limit> s_limits = FrozenDictionary<string, Limit>.Empty;

    /// <summary>Replaces what the configuration says, every value object at once.</summary>
    /// <param name="limits">Each value object's name, and what is configured for it.</param>
    internal static void Set(IEnumerable<KeyValuePair<string, Limit>> limits)
    {
        Volatile.Write(ref s_limits, limits.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase));
        StoredFileRules.Forget();
    }

    /// <summary>The rules of the value object named <paramref name="name" />: what is configured, else what it declares.</summary>
    internal static FileRules Over(string name, FileRules declared) =>
        Volatile.Read(ref s_limits).TryGetValue(name, out var limit)
            ? declared with { MaxSize = limit.MaxSize ?? declared.MaxSize, Types = limit.Types ?? declared.Types }
            : declared;

    /// <summary>What is configured for one value object: either may be left to what it declares.</summary>
    /// <param name="MaxSize">The most bytes, or null.</param>
    /// <param name="Types">The extensions, normalised (<see cref="FileRules.Extensions" />), or null.</param>
    internal readonly record struct Limit(long? MaxSize, IReadOnlyList<string>? Types);
}
