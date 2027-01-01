// EF1001: QueryCompiler is EF Core's own, in its Internal namespace. Deriving from it is the one seam that reads a query
// before EF Core turns the values it was handed into parameters, so a range the query was handed is read end by end.
#pragma warning disable EF1001

using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Query;
using Microsoft.EntityFrameworkCore.Query.Internal;
using Microsoft.EntityFrameworkCore.Storage;

namespace Rask.Data;

/// <summary>
///     EF Core's query compiler, reading each expression-bodied getter as its body (<see cref="QueriedGetters" />) and a range's <c>Contains</c> and <c>Overlaps</c> as the comparisons of its ends
///     (<see cref="RangeQueryRewrite" />) and an order by a country as one by its name
///     (<see cref="CodeNames" />), before the values the query was handed become parameters:
///     <c>report.Period.Contains(f.At)</c> then hands the period's two ends, not the period.
/// </summary>
internal sealed class RangeQueryCompiler(
    IQueryContextFactory queryContextFactory,
    ICompiledQueryCache compiledQueryCache,
    ICompiledQueryCacheKeyGenerator compiledQueryCacheKeyGenerator,
    IDatabase database,
    IDiagnosticsLogger<DbLoggerCategory.Query> logger,
    ICurrentDbContext currentContext,
    IEvaluatableExpressionFilter evaluatableExpressionFilter,
    IModel model)
    : QueryCompiler(
        queryContextFactory,
        compiledQueryCache,
        compiledQueryCacheKeyGenerator,
        database,
        logger,
        currentContext,
        evaluatableExpressionFilter,
        model)
{
    public override Expression ExtractParameters(
        Expression query,
        Dictionary<string, object?> parameters,
        IDiagnosticsLogger<DbLoggerCategory.Query> logger,
        bool compiledQuery = false) =>
        base.ExtractParameters(CodeNames.Written(RangeQueryRewrite.Instance.Visit(QueriedGetters.Inlined(query))), parameters, logger, compiledQuery);
}
