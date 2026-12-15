using System.ComponentModel;
using Rask.Core.Authorization;

namespace Rask.Data;

/// <summary>
///     What the generated read face of an archivable aggregate — one that declares <c>public Timestamp? ArchivedAt { get;
///     private set; }</c> and opens <c>Archive()</c> and <c>Restore()</c> — asks for a list row's ⋯ menu. Written by
///     generated code only.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class GeneratedArchiving
{
    /// <summary>
    ///     Whether the signed-in user meets the roles of <paramref name="aggregate" />'s <c>Archive</c> — what a list row's
    ///     menu shows its archive and restore by; the entry asks the whole rule when it runs.
    /// </summary>
    /// <param name="aggregate">The aggregate.</param>
    /// <returns>True when the roles admit the user.</returns>
    public static bool Admits(Type aggregate)
    {
        ArgumentNullException.ThrowIfNull(aggregate);
        return AccessRule.AdmitsNow(Current.Principal, OperationRules.TryGet(aggregate, "Archive", out var rule) ? rule : []);
    }
}
