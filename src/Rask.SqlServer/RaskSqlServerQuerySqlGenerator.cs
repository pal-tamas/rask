// EF1001: SqlServerQuerySqlGenerator and ISqlServerSingletonOptions are the provider's own SQL writer and its options, in
// its Internal namespaces; the text ORDER BY is written by deriving from the one SQL Server queries are written by.
#pragma warning disable EF1001

using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Query;
using Microsoft.EntityFrameworkCore.Query.SqlExpressions;
using Microsoft.EntityFrameworkCore.SqlServer.Infrastructure.Internal;
using Microsoft.EntityFrameworkCore.SqlServer.Query.Internal;
using Microsoft.EntityFrameworkCore.Storage;

namespace Rask.SqlServer;

/// <summary>
///     SQL Server's query SQL, with every text <c>ORDER BY</c> in the app's language: <c>ORDER BY [d].[Name] COLLATE
///     Hungarian_100_CI_AS_SC</c> (<see cref="SqlServerTextOrder" />).
/// </summary>
/// <remarks>
///     <para>
///         Every ordering of text — a column, a value object's text, an expression — the window functions' too; not a key
///         or a foreign key, which orders by its bytes elsewhere and is never shown in a language's order; not one that
///         says its collation already (<c>EF.Functions.Collate</c>, the obsolete <c>InTextOrder()</c>), nor a column the
///         model gave a collation of its own.
///     </para>
///     <para>
///         Not inside a <c>SELECT DISTINCT</c>, whose <c>ORDER BY</c> SQL Server holds to the select list it repeats
///         exactly (error 145): such a query orders by the column's own collation. Pushed down into a subquery — as a
///         <c>Distinct()</c> followed by an <c>OrderBy</c> is — the outer <c>ORDER BY</c> is in the language again.
///     </para>
/// </remarks>
/// <param name="dependencies">The provider's.</param>
/// <param name="typeMappingSource">The provider's.</param>
/// <param name="sqlServerSingletonOptions">The provider's.</param>
/// <param name="collation">The collation each text <c>ORDER BY</c> gets.</param>
internal sealed class RaskSqlServerQuerySqlGenerator(
    QuerySqlGeneratorDependencies dependencies,
    IRelationalTypeMappingSource typeMappingSource,
    ISqlServerSingletonOptions sqlServerSingletonOptions,
    string collation)
    : SqlServerQuerySqlGenerator(dependencies, typeMappingSource, sqlServerSingletonOptions)
{
    private readonly Stack<bool> _distinct = new();

    protected override Expression VisitSelect(SelectExpression selectExpression)
    {
        _distinct.Push(selectExpression.IsDistinct);
        try
        {
            return base.VisitSelect(selectExpression);
        }
        finally
        {
            _distinct.Pop();
        }
    }

    protected override Expression VisitOrdering(OrderingExpression orderingExpression) =>
        base.VisitOrdering(Collated(orderingExpression));

    private OrderingExpression Collated(OrderingExpression ordering) =>
        _distinct.TryPeek(out var distinct) && distinct || !IsText(ordering.Expression)
            ? ordering
            : new OrderingExpression(new CollateExpression(ordering.Expression, collation), ordering.IsAscending);

    private static bool IsText(SqlExpression expression) =>
        expression.TypeMapping is StringTypeMapping
        && expression is not CollateExpression
        && !(expression is ColumnExpression { Column: { } column } && (IsKey(column) || HasCollation(column)));

    private static bool IsKey(IColumnBase column) =>
        column.PropertyMappings.Any(static m => m.Property.IsKey() || m.Property.IsForeignKey());

    private static bool HasCollation(IColumnBase column) =>
        column.PropertyMappings.Any(static m => m.Property.FindAnnotation(OwnCollationConvention.Annotation) is not null);
}
