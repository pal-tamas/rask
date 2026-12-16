namespace Rask.Data;

/// <summary>
///     A read was stopped because a row of ANOTHER tenant reached it: the guard behind the tenant filter failed closed.
/// </summary>
/// <remarks>
///     <para>
///         The tenant filter is the first line: every read of a <see cref="IBelongsTo{TTenant}" /> table carries
///         <c>WHERE TenantId = @tenant</c>. This is the second. As a query runs, its SQL has to name the tenant in flight
///         (<see cref="TenantReadGuard" />), and as each row is materialized its <c>TenantId</c> is compared with that
///         tenant. A row of another tenant means the first line failed — a filter bound to the wrong tenant, a read that
///         lost it, a query cached from another tenant's flow — and the read throws before the row can reach a page, an
///         export or a cache.
///     </para>
///     <para>
///         It is a bug, never an answer: nothing catches it, and it is logged at <c>Critical</c> with the table, both
///         tenants and the call site, and never a value of the row. <c>Tenant.Across()</c>, <c>Tenant.None()</c>,
///         <c>Query.Across(reason)</c> and a test's <c>IgnoreQueryFilters()</c> are the deliberate ways across, and the
///         guard stands aside inside them.
///     </para>
/// </remarks>
#pragma warning disable CA1710 // named by the owner as what happened, like Forbidden: "Exception" would read worse at every catch
#pragma warning disable S3376 // as CA1710
public sealed class TenantLeakBlocked : Exception
#pragma warning restore S3376
#pragma warning restore CA1710
{
    /// <summary>Creates the exception with a default message.</summary>
    public TenantLeakBlocked()
        : this("A row of another tenant reached a read, and the read was stopped.")
    {
    }

    /// <summary>Creates the exception with <paramref name="message" />.</summary>
    /// <param name="message">What was stopped.</param>
    public TenantLeakBlocked(string message)
        : base(message)
    {
    }

    /// <summary>Creates the exception with <paramref name="message" /> and the exception that caused it.</summary>
    /// <param name="message">What was stopped.</param>
    /// <param name="innerException">The exception that led to this one.</param>
    public TenantLeakBlocked(string message, Exception? innerException)
        : base(message, innerException)
    {
    }

    private TenantLeakBlocked(string table, Guid? expected, Guid? found, string message)
        : base(message)
    {
        Table = table;
        Expected = expected;
        Found = found;
    }

    /// <summary>The entity, or the table, the foreign row came from; null when the exception was made by hand.</summary>
    public string? Table { get; }

    /// <summary>The tenant in flight, which the read was for; null when there was none.</summary>
    public Guid? Expected { get; }

    /// <summary>The tenant the row belongs to; null when the query itself was stopped, before any row was read.</summary>
    public Guid? Found { get; }

    /// <summary>A row of <paramref name="found" /> was materialized for a read of <paramref name="expected" />.</summary>
    internal static TenantLeakBlocked ForRow(string entity, Guid? expected, Guid found) =>
        new(entity, expected, found,
            $"A '{entity}' row of tenant {found} reached a read for {Named(expected)}, so the read was stopped before the row " +
            "could reach a page, an export or a cache. The tenant filter did not hold for this query: this is a bug to " +
            $"report, never one to catch. Work that deliberately spans tenants says {TenantInFlight.Named}.Across().");

    /// <summary>A query of <paramref name="table" /> was about to run without naming <paramref name="expected" />.</summary>
    internal static TenantLeakBlocked ForQuery(string table, Guid? expected) =>
        new(table, expected, null,
            (expected is { } tenant
                ? $"A query of the tenant table {table} for tenant {tenant} was about to run without its tenant filter naming it, "
                : $"A query of the tenant table {table} was about to run with no tenant in flight and no tenant filter, ") +
            "so it was stopped before it reached the database. This is a bug to report, never one to catch. Work that " +
            $"deliberately spans tenants says {TenantInFlight.Named}.Across().");

    private static string Named(Guid? tenant) => tenant is { } named ? $"tenant {named}" : "no tenant";
}
