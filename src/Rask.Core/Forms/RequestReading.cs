using System.Runtime.CompilerServices;
using Rask.Values;

namespace Rask.Core.Forms;

/// <summary>What an entry's request was read as: whose, at which version, and every value it held.</summary>
/// <remarks>
///     Written by Rask.Data as it reads one, and asked by the entry the request is handed to and by a delete beside its form.
///     Kept beside the request and not in it, for as long as the request lives: a copy, one built by hand and one read off
///     JSON were not read off the store, and have none.
/// </remarks>
/// <param name="Key">The id of the aggregate it was read off.</param>
/// <param name="Version">The version the aggregate was at.</param>
/// <param name="Fields">The values it held.</param>
/// <param name="Committed">
///     Whether the version is one that stays: read inside a transaction that may be rolled back it can come to name another
///     save, so the values are compared even when the versions agree.
/// </param>
internal sealed record RequestReading(object Key, RowVersion Version, StoredFields Fields, bool Committed)
{
    private static readonly ConditionalWeakTable<object, RequestReading> Readings = new();

    internal static RequestReading? Of(object request) => Readings.TryGetValue(request, out var reading) ? reading : null;

    internal static void Remember(object request, RequestReading reading) => Readings.AddOrUpdate(request, reading);

    internal static void Forget(object request) => Readings.Remove(request);
}
