using System.Runtime.CompilerServices;
using Rask.Core.Querying;

namespace Rask.Data;

/// <summary>
///     Tells Rask.Core which tenant a query's read runs in — the one its reads are filtered by — so a query whose read
///     depends on the tenant alone shares its result with that tenant's other sessions, and with no other tenant's.
/// </summary>
internal static class SharedQueryTenant
{
    // CA2255 warns that a module initializer in a library surprises its consumer. It assigns one hook Rask.Core reads
    // when a query reads, which nothing an app calls could set before its first page shows one.
#pragma warning disable CA2255
    [ModuleInitializer]
#pragma warning restore CA2255
    internal static void Register() => SharedQueries.Tenant = InFlight;

    // No tenant, a deliberate Across, or one that cannot be told (the user's claim and the resolver disagree): the
    // query reads as the session's own.
    private static Guid? InFlight()
    {
        try
        {
            return TenantInFlight.Key is { } tenant && tenant != TenantInFlight.Nobody ? tenant : null;
        }
        catch (Forbidden)
        {
            return null;
        }
    }
}
