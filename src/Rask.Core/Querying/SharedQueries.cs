using System.Globalization;

namespace Rask.Core.Querying;

/// <summary>
///     The call sites whose results a tenant's sessions share, and the tenant a read belongs to: a save outdates the
///     shared results that read what it wrote, and an event the shared results a query names it for
///     (<c>.On&lt;E&gt;()</c>), before the queries holding them read again.
/// </summary>
internal static class SharedQueries
{
    private static readonly Lock Gate = new();
    private static SharedQuery[] _all = [];

    /// <summary>
    ///     The tenant the work in flight reads in, or null when it reads in none — no tenant, or one that cannot be told
    ///     — and then nothing is shared. Set by the data layer, which knows; with none set, no query is shared.
    /// </summary>
    internal static Func<Guid?> Tenant { get; set; } = static () => null;

    /// <summary>
    ///     Whether what a read of these types hands back can differ from one user of a tenant to the next — a member a gate
    ///     hides from some of them — so it is never shared. Set by Rask.Data; false without it.
    /// </summary>
    internal static Func<Type[], bool> Personal { get; set; } = static _ => false;

    /// <summary>
    ///     The database the read in flight runs against — the app's read identity — so a tenant of one app never shares a
    ///     result with the same tenant of another in the process. Set by Rask.Data; null without it.
    /// </summary>
    internal static Func<object?> Database { get; set; } = static () => null;

    internal static void Add(SharedQuery query)
    {
        lock (Gate)
        {
            _all = [.. _all, query];
        }
    }

    /// <summary>
    ///     What a read in flight now shares its result under: the tenant, and the cultures it formats and orders text in.
    ///     Null when there is no tenant to share it with.
    /// </summary>
    internal static SharedKey? KeyNow(Type[] reads) =>
        !Personal(reads) && Tenant() is { } tenant
            ? new SharedKey(Database(), tenant, CultureInfo.CurrentCulture.Name, CultureInfo.CurrentUICulture.Name)
            : null;

    /// <summary>A save of <paramref name="types" /> committed at <paramref name="at" />: the shared results over them are out of date.</summary>
    internal static void Saved(IReadOnlyCollection<Type> types, DateTimeOffset at)
    {
        foreach (var query in Volatile.Read(ref _all).Where(query => query.Reads.Any(types.Contains)))
        {
            query.Outdate(at);
        }
    }

    /// <summary>
    ///     <paramref name="e" /> was published at <paramref name="at" />: the shared results a query holding them reads again
    ///     on (<c>.On&lt;E&gt;()</c>) are out of date — for every session sharing them, and for a page that opens before its
    ///     own session is handed the event.
    /// </summary>
    internal static void Published(object e, DateTimeOffset at)
    {
        foreach (var query in Volatile.Read(ref _all))
        {
            query.Published(e, at);
        }
    }
}
