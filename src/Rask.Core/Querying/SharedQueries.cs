using System.Globalization;

namespace Rask.Core.Querying;

/// <summary>
///     The call sites whose results a tenant's sessions share, and the tenant a read belongs to: a save outdates the
///     shared results that read what it wrote, before the queries holding them read again.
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
    internal static SharedKey? KeyNow() =>
        Tenant() is { } tenant ? new SharedKey(tenant, CultureInfo.CurrentCulture.Name, CultureInfo.CurrentUICulture.Name) : null;

    /// <summary>A save of <paramref name="types" /> committed at <paramref name="at" />: the shared results over them are out of date.</summary>
    internal static void Saved(IReadOnlyCollection<Type> types, DateTimeOffset at)
    {
        foreach (var query in Volatile.Read(ref _all))
        {
            if (query.Reads.Any(types.Contains))
            {
                query.Outdate(at);
            }
        }
    }
}
