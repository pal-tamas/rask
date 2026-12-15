using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Rask.Data;

/// <summary>
///     The rows of a read face that hold given values in a write entity's columns — what a store rule's sentence reads
///     after the database refused a save, to name the row it collided with or the rows that still point at a deleted one.
/// </summary>
/// <remarks>
///     <para>
///         A write property is found on the face by its COLUMN, which is what the two share: the face mirrors the write
///         model's mapping, so a renamed column, a value object's member and a typed id all line up without a guess at
///         names. A column the face does not have makes no condition, and the caller says its neutral sentence instead.
///     </para>
///     <para>
///         Read through the face's own filters — the tenant's above all, so another tenant's row is never found — with the
///         soft delete's lifted: a row only marked deleted still holds its value in the database's index, and still points.
///     </para>
/// </remarks>
internal static class ReadFaceRows
{
    /// <summary>
    ///     The condition, over a row of <paramref name="read" />, that it holds one of <paramref name="anyOf" /> — each a set of
    ///     write properties and their values, all equal — is not the row <paramref name="notSelf" /> names, and is kept by
    ///     <paramref name="filter" />; null when a column has no counterpart on the face.
    /// </summary>
    internal static LambdaExpression? Where(
        IEntityType read,
        IReadOnlyList<IReadOnlyList<(IReadOnlyProperty Property, object? Value)>> anyOf,
        IReadOnlyList<(IReadOnlyProperty Property, object? Value)>? notSelf = null,
        LambdaExpression? filter = null)
    {
        var row = Expression.Parameter(read.ClrType, "row");
        Expression? any = null;

        foreach (var values in anyOf)
        {
            if (AllEqual(read, row, values) is not { } all)
            {
                return null;
            }

            any = any is null ? all : Expression.OrElse(any, all);
        }

        if (any is null)
        {
            return null;
        }

        if (notSelf is { Count: > 0 })
        {
            if (AllEqual(read, row, notSelf) is not { } self)
            {
                return null;
            }

            any = Expression.AndAlso(any, Expression.Not(self));
        }

        if (filter is not null)
        {
            any = Expression.AndAlso(any, new Rebound(filter.Parameters[0], row).Visit(filter.Body));
        }

        return Expression.Lambda(any, row);
    }

    /// <summary>
    ///     The first row <paramref name="where" /> keeps, by the face's key, or null — with the rows its references name
    ///     loaded (<c>held.Driver.Name</c>), in the same one query.
    /// </summary>
    internal static TRead? First<[DynamicallyAccessedMembers(DataTrimming.Entity)] TRead>(DbContext read, LambdaExpression where)
        where TRead : class =>
        WithReferences(read, Ordered<TRead>(read, where)).FirstOrDefault();

    /// <inheritdoc cref="First{TRead}(DbContext, LambdaExpression)" />
    internal static Task<TRead?> FirstAsync<[DynamicallyAccessedMembers(DataTrimming.Entity)] TRead>(
        DbContext read, LambdaExpression where, CancellationToken cancellationToken)
        where TRead : class =>
        WithReferences(read, Ordered<TRead>(read, where)).FirstOrDefaultAsync(cancellationToken);

    /// <summary>
    ///     <paramref name="rows" /> with each reference navigation of the read face <typeparamref name="TRead" /> loaded —
    ///     the row a column points at, one level deep — joined into the same one query, so a sentence or a getter that
    ///     reads <c>row.Driver.Name</c> finds it. A collection is left out: it would multiply the row, and the callers
    ///     read one row; so is a <c>HasOne</c> getter, which EF Core maps nothing for.
    /// </summary>
    internal static IQueryable<TRead> WithReferences<[DynamicallyAccessedMembers(DataTrimming.Entity)] TRead>(DbContext read, IQueryable<TRead> rows)
        where TRead : class
    {
        if (read.Model.FindEntityType(typeof(TRead)) is not { } face)
        {
            return rows;
        }

        foreach (var navigation in face.GetNavigations())
        {
            if (!navigation.IsCollection)
            {
                rows = rows.Include(navigation.Name);
            }
        }

        return rows;
    }

    /// <summary>The rows <paramref name="where" /> keeps.</summary>
    internal static IQueryable<TRead> Rows<[DynamicallyAccessedMembers(DataTrimming.Entity)] TRead>(DbContext read, LambdaExpression where)
        where TRead : class =>
        read.Set<TRead>()
            .AsNoTracking()
            .IgnoreQueryFilters([ModelBuilderExtensions.SoftDeleteFilter])
            .Where((Expression<Func<TRead, bool>>)where);

    /// <summary>The same, in the order of the face's key, so "the first" is the same row each time.</summary>
    internal static IQueryable<TRead> Ordered<[DynamicallyAccessedMembers(DataTrimming.Entity)] TRead>(DbContext read, LambdaExpression where)
        where TRead : class
    {
        IQueryable<TRead> rows = Rows<TRead>(read, where);
        if (read.Model.FindEntityType(typeof(TRead))?.FindPrimaryKey() is not { } key)
        {
            return rows;
        }

        var row = Expression.Parameter(typeof(TRead), "row");
        IOrderedQueryable<TRead>? ordered = null;
        foreach (var property in key.Properties)
        {
            var by = Expression.Lambda<Func<TRead, object?>>(Expression.Convert(StoredProperty.Of(row, property), typeof(object)), row);
            ordered = ordered is null ? rows.OrderBy(by) : ordered.ThenBy(by);
        }

        return ordered ?? rows;
    }

    private static Expression? AllEqual(
        IEntityType read, ParameterExpression row, IReadOnlyList<(IReadOnlyProperty Property, object? Value)> values)
    {
        Expression? all = null;

        foreach (var (property, value) in values)
        {
            if (Counterpart(read, property) is not { } face)
            {
                return null;
            }

            var stored = Access(row, face);
            Expression equal = value is null
                ? Expression.Equal(stored, Expression.Constant(null, stored.Type))
                : Expression.Equal(stored, QueryParameter.Of(value, stored.Type));
            all = all is null ? equal : Expression.AndAlso(all, equal);
        }

        return all;
    }

    /// <summary>
    ///     The face's member over the column <paramref name="write" /> maps to, read off <paramref name="row" /> — or null
    ///     when the face has no such column.
    /// </summary>
    internal static Expression? At(IEntityType read, ParameterExpression row, IReadOnlyProperty write) =>
        Counterpart(read, write) is { } face ? Access(row, face) : null;

    /// <summary><paramref name="filter" />, declared over the write entity, as a condition over <paramref name="row" /> of the face.</summary>
    internal static Expression Rebind(LambdaExpression filter, ParameterExpression row) =>
        new Rebound(filter.Parameters[0], row).Visit(filter.Body);

    // The face's property on the same column as the write model's.
    private static IReadOnlyProperty? Counterpart(IEntityType read, IReadOnlyProperty write)
    {
        var column = ColumnOf(write);
        return column is null
            ? null
            : read.GetFlattenedProperties().FirstOrDefault(p => string.Equals(ColumnOf(p), column, StringComparison.Ordinal));
    }

    private static string? ColumnOf(IReadOnlyProperty property) =>
        StoreObjectIdentifier.Create(property.DeclaringType.ContainingEntityType, StoreObjectType.Table) is { } table
            ? property.GetColumnName(table)
            : property.GetColumnName();

    // A member of a complex property is reached through it, `row.Km.Start`; any other property as EF Core reads it.
    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "The members are a read face's mapped complex property and its member, which the model already roots.")]
    private static Expression Access(ParameterExpression row, IReadOnlyProperty property)
    {
        if (property.DeclaringType is not IReadOnlyComplexType)
        {
            return StoredProperty.Of(row, property);
        }

        var path = new List<string> { property.Name };
        for (var type = property.DeclaringType; type is IReadOnlyComplexType complex; type = complex.ComplexProperty.DeclaringType)
        {
            path.Insert(0, complex.ComplexProperty.Name);
        }

        Expression at = row;
        foreach (var member in path)
        {
            at = Expression.PropertyOrField(at, member);
        }

        return at;
    }

    // A filter declared over the write entity, read over the face: each member found again by its name.
    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "The members are the read face's mapped counterparts of those the filter names, which the model already roots.")]
    private sealed class Rebound(ParameterExpression from, ParameterExpression to) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) => node == from ? to : node;

        protected override Expression VisitMember(MemberExpression node)
        {
            var target = node.Expression is null ? null : Visit(node.Expression);
            return target is not null && node.Member.DeclaringType is { } declaring && !declaring.IsAssignableFrom(target.Type)
                ? Expression.PropertyOrField(target, node.Member.Name)
                : node.Update(target);
        }
    }
}
