using System.Data.Common;
using System.Diagnostics;
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Rask.Data;

/// <summary>
///     The read guard behind the tenant filter: a read that would hand back a row of another tenant throws
///     <see cref="TenantLeakBlocked" /> instead — fails CLOSED — before the row reaches a page, an export or a cache.
/// </summary>
/// <remarks>
///     <para>
///         Three hooks, each one cheap:
///     </para>
///     <list type="bullet">
///         <item>
///             As a query is COMPILED, a lift of the tenant filter in it is tagged (<see cref="UnfilteredReads" />): once
///             per query shape.
///         </item>
///         <item>
///             As its command is EXECUTED, the tenant in flight is read once and kept on the context
///             (<see cref="TenantReadState" />), and a LINQ query that reads a tenant table must name that tenant in its
///             SQL (<see cref="TenantTables" />) — the check that covers a projection, which materializes no entity.
///         </item>
///         <item>
///             As each row is MATERIALIZED — tracked or not, the entity a projection carries, an included child — its
///             <c>TenantId</c> is compared with the kept tenant: one comparison, no allocation.
///         </item>
///     </list>
///     <para>
///         It stands aside inside <c>Tenant.Across()</c> and <c>Tenant.None()</c>, for a query tagged as lifting the
///         filter, and for a context that is not <see cref="ITenantScoped" /> — whose filter, if any, is not Rask's. It
///         compares with the tenant in flight, so it catches a filter that did not hold; it cannot catch a tenant in flight
///         that is itself wrong — that is what resetting the ambient scope at every session's render, event and fetch is for.
///     </para>
///     <para>
///         Not an interceptor of its own: the write context's <see cref="WritableChildrenInterceptor" /> and the read
///         context's <see cref="ForUpdateInterceptor" /> call it. A singleton interceptor is part of EF Core's service-provider
///         cache key, so a second one — met in another order on another path — would be another provider for every context.
///     </para>
/// </remarks>
internal static partial class TenantReadGuard
{
    /// <summary>As a query is compiled: every lift of the tenant filter in it, tagged (<see cref="UnfilteredReads" />).</summary>
    internal static Expression Mark(Expression queryExpression) => UnfilteredReads.Mark(queryExpression);

    /// <summary>As a row is materialized: its tenant, compared with the one its query was run for.</summary>
    /// <exception cref="TenantLeakBlocked">The row belongs to another tenant.</exception>
    internal static void Check(in MaterializationInterceptionData materializationData)
    {
        if (TenantReadState.Of(materializationData.Context) is { Checks: true } state &&
            state.ColumnOf(materializationData.EntityType) is { IsGuarded: true } column &&
            column.Read(materializationData) is { } found &&
            found != state.Expected)
        {
            throw Blocked(
                materializationData.Context,
                TenantLeakBlocked.ForRow(materializationData.EntityType.ClrType.Name, state.Expected, found));
        }
    }

    /// <summary>
    ///     As a command is executed: what its rows must belong to, kept on the context; and a LINQ query of a tenant table
    ///     that does not name the tenant in flight is stopped before it runs.
    /// </summary>
    /// <exception cref="TenantLeakBlocked">The query reads a tenant table without naming the tenant in flight.</exception>
    internal static void Expect(DbCommand command, CommandEventData eventData)
    {
        if (eventData.Context is not { } context || context is not ITenantScoped)
        {
            return;
        }

        var state = TenantReadState.For(context);
        state.Checks = false;

        // A save's RETURNING reads no entity back, and a raw command is the caller's own SQL.
        var query = eventData.CommandSource == CommandSource.LinqQuery;
        if ((!query && eventData.CommandSource != CommandSource.FromSqlQuery) ||
            TenantInFlight.IsAcrossTenants || TenantInFlight.IsCleared)
        {
            return;
        }

        var sql = command.CommandText;
        var tables = TenantTables.Of(context);
        if (tables.ReadBy(sql) is not { } table || UnfilteredReads.IsMarked(sql))
        {
            return;
        }

        var expected = InFlight(out var unresolved);
        state.Expected = expected;
        state.Checks = true;

        // A resolver that named no tenant makes the filter match nothing, and binds no tenant to look for. A query whose
        // outermost WHERE was folded to false (a Contains over an empty list) reads no row at all, so binds none either.
        if (query && !unresolved && (expected is not { } tenant || !tables.NamesStored(command, tenant)) && !ReadsNothing.Is(sql))
        {
            throw Blocked(context, TenantLeakBlocked.ForQuery(table, expected));
        }
    }

    // The tenant in flight. A claim the resolver refuses is no tenant: the read it guards was refused already.
    private static Guid? InFlight(out bool unresolved)
    {
        unresolved = false;
        Guid? key;
        try
        {
            key = TenantInFlight.Key;
        }
        catch (Forbidden)
        {
            return null;
        }

        if (key is null && TenantInFlight.IsUnresolved)
        {
            unresolved = true;
            return TenantInFlight.Nobody;
        }

        return key;
    }

    private static TenantLeakBlocked Blocked(DbContext context, TenantLeakBlocked blocked)
    {
        var logger = context.GetInfrastructure().GetService(typeof(ILoggerFactory)) is ILoggerFactory factory
            ? factory.CreateLogger(typeof(TenantReadGuard).FullName!)
            : NullLogger.Instance;
        LeakBlocked(logger, blocked.Table, blocked.Expected, blocked.Found, CallSite());
        return blocked;
    }

    // The first frame of the app's own code on the stack, by name only. A read awaited from async code is materialized
    // on the continuation, where the app's frame is not on the stack yet: the exception's own trace then carries it.
    private static string CallSite()
    {
        foreach (var frame in new StackTrace(2, fNeedFileInfo: false).ToString().Split('\n'))
        {
            var line = frame.Trim();
            if (line.StartsWith("at ", StringComparison.Ordinal) &&
                !line.StartsWith("at System.", StringComparison.Ordinal) &&
                !line.StartsWith("at Microsoft.", StringComparison.Ordinal) &&
                !line.StartsWith("at Rask.Data.", StringComparison.Ordinal) &&
                !line.StartsWith("at Npgsql", StringComparison.Ordinal))
            {
                return line[3..];
            }
        }

        return "(an async continuation; see the exception's stack trace)";
    }

    [LoggerMessage(
        EventId = 1,
        Level = LogLevel.Critical,
        Message = "Tenant leak blocked: a read of {Table} for tenant {Expected} met tenant {Found} and was stopped. Call site: {CallSite}")]
    private static partial void LeakBlocked(ILogger logger, string? table, Guid? expected, Guid? found, string callSite);
}
