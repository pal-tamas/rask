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
///         The one instance is added to every Rask context's options: a materialization interceptor is part of EF Core's
///         service-provider cache key.
///     </para>
/// </remarks>
internal sealed partial class TenantReadGuard : DbCommandInterceptor, IMaterializationInterceptor, IQueryExpressionInterceptor
{
    /// <summary>The one instance.</summary>
    internal static readonly TenantReadGuard Instance = new();

    private TenantReadGuard()
    {
    }

    /// <inheritdoc />
    public Expression QueryCompilationStarting(Expression queryExpression, QueryExpressionEventData eventData) =>
        UnfilteredReads.Mark(queryExpression);

    /// <inheritdoc />
    public override InterceptionResult<DbDataReader> ReaderExecuting(
        DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result)
    {
        Expect(command, eventData);
        return result;
    }

    /// <inheritdoc />
    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
    {
        Expect(command, eventData);
        return ValueTask.FromResult(result);
    }

    /// <inheritdoc />
    public InterceptionResult<object> CreatingInstance(MaterializationInterceptionData materializationData, InterceptionResult<object> result)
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

        return result;
    }

    // What the command's rows must belong to, kept on the context; and a LINQ query of a tenant table that does not name
    // the tenant in flight is stopped before it runs.
    private static void Expect(DbCommand command, CommandEventData eventData)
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

        // A resolver that named no tenant makes the filter match nothing, and binds no tenant to look for.
        if (query && !unresolved && (expected is not { } tenant || !tables.NamesStored(command, tenant)))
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
