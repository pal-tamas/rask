using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Rask.Values;

namespace Rask.Data;

/// <summary>
///     The read's own filter over <c>ArchivedAt</c> — never a query filter on the model, so a row that points at an archived
///     one still joins it, and still shows its name.
/// </summary>
internal static class ArchivedRowsFilter
{
    // EF.Property<Timestamp?>(entity, name), captured from a real expression rather than through MakeGenericMethod — no
    // reflection for the trimmer to be unable to follow.
    private static readonly MethodInfo EfPropertyTimestamp =
        ((MethodCallExpression)((Expression<Func<object, Timestamp?>>)(e => EF.Property<Timestamp?>(e, Columns.ArchivedAt))).Body)
        .Method;

    /// <summary><paramref name="rows" /> narrowed to what <paramref name="which" /> asks, when the set can be archived.</summary>
    internal static IQueryable<T> Apply<[DynamicallyAccessedMembers(DataTrimming.Entity)] T>(IQueryable<T> rows, DbContext context, ArchivedRows which)
        where T : class =>
        which == ArchivedRows.Shown || !ConventionRegistry.IsArchivable(typeof(T)) ||
        context.Model.FindEntityType(typeof(T))?.FindProperty(Columns.ArchivedAt) is null
            ? rows
            : rows.Where(Filter<T>(archived: which == ArchivedRows.Only));

    // `e => EF.Property<Timestamp?>(e, "ArchivedAt") == null`, a reference compared with null, never the record's own ==.
    private static Expression<Func<T, bool>> Filter<T>(bool archived)
    {
        var row = Expression.Parameter(typeof(T), "e");
        var archivedAt = Expression.Call(EfPropertyTimestamp, row, Expression.Constant(Columns.ArchivedAt));
        var isNull = Expression.ReferenceEqual(archivedAt, Expression.Constant(null, typeof(Timestamp)));
        return Expression.Lambda<Func<T, bool>>(archived ? Expression.Not(isNull) : isNull, row);
    }
}
