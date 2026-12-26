using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Rask.Values;

namespace Rask.Data;

/// <summary>
///     The read's own filter over <c>ArchivedAt</c> — never a query filter on the model, so a row that points at an archived
///     one still joins it, and still shows its name.
/// </summary>
internal static class ArchivedRowsFilter
{
    // EF.Property<Moment?>(entity, name), captured from a real expression rather than through MakeGenericMethod — no
    // reflection for the trimmer to be unable to follow. For a column no member of the class maps: a read face's shadow one.
    private static readonly MethodInfo EfPropertyMoment =
        ((MethodCallExpression)((Expression<Func<object, Moment?>>)(e => EF.Property<Moment?>(e, Columns.ArchivedAt))).Body)
        .Method;

    /// <summary><paramref name="rows" /> narrowed to what <paramref name="which" /> asks, when the set can be archived.</summary>
    internal static IQueryable<T> Apply<[DynamicallyAccessedMembers(DataTrimming.Entity)] T>(IQueryable<T> rows, DbContext context, ArchivedRows which)
        where T : class =>
        which == ArchivedRows.Shown || !Archivable(typeof(T)) ||
        context.Model.FindEntityType(typeof(T))?.FindProperty(Columns.ArchivedAt) is not { } archivedAt
            ? rows
            : rows.Where(Filter<T>(archivedAt, archived: which == ArchivedRows.Only));

    // A read face (CrateRead) is no entity the build declared: whether its rows can be archived is the aggregate's it
    // reads (Crate) — the face's own type would say no, and a list would show the archived row.
    private static bool Archivable(Type rows) =>
        ConventionRegistry.IsArchivable(ReadModelRegistry.MappingOf(rows)?.WriteType ?? rows);

    // `e => e.ArchivedAt == null`, a reference compared with null, never the record's own ==. The member EF mapped — the
    // declared property, or the backing field of a private one — not a lookup by name, so a moment of the app's own declared
    // from Moment reads as its own type; a shadow column is read by name.
    private static Expression<Func<T, bool>> Filter<T>(IReadOnlyProperty archivedAt, bool archived)
    {
        var row = Expression.Parameter(typeof(T), "e");
        Expression value = ((MemberInfo?)archivedAt.PropertyInfo ?? archivedAt.FieldInfo) is { } member
            ? Expression.MakeMemberAccess(row, member)
            : Expression.Call(EfPropertyMoment, row, Expression.Constant(Columns.ArchivedAt));
        var isNull = Expression.ReferenceEqual(value, Expression.Constant(null, value.Type));
        return Expression.Lambda<Func<T, bool>>(archived ? Expression.Not(isNull) : isNull, row);
    }
}
