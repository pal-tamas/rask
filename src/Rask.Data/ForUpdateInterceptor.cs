using System.Data.Common;
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Rask.Data;

/// <summary>
///     Guards a read face's rows by tenant (<see cref="TenantReadGuard" />), and writes a read face's <c>ForUpdate()</c> in the database's own words (<see cref="ForUpdateSql" />) on the read
///     context, which carries none of the write side's interceptors — and refuses a count of a locked query there.
/// </summary>
internal sealed class ForUpdateInterceptor : DbCommandInterceptor, IQueryExpressionInterceptor, IMaterializationInterceptor
{
    internal static readonly ForUpdateInterceptor Instance = new();

    private ForUpdateInterceptor()
    {
    }

    public override InterceptionResult<DbDataReader> ReaderExecuting(
        DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result)
    {
        ForUpdateSql.Apply(command, eventData.Context);
        TenantReadGuard.Expect(command, eventData);
        return result;
    }

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
    {
        ForUpdateSql.Apply(command, eventData.Context);
        TenantReadGuard.Expect(command, eventData);
        return ValueTask.FromResult(result);
    }

    public Expression QueryCompilationStarting(Expression queryExpression, QueryExpressionEventData eventData)
    {
        ForUpdateSql.RefuseAggregate(queryExpression);
        return TenantReadGuard.Mark(queryExpression);
    }

    // A read face's row of another tenant stops the read, as on the write side (TenantReadGuard).
    public InterceptionResult<object> CreatingInstance(MaterializationInterceptionData materializationData, InterceptionResult<object> result)
    {
        TenantReadGuard.Check(materializationData);
        return result;
    }
}
