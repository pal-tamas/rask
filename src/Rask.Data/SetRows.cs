using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Rask.Data;

/// <summary>
///     The rows a query of a read face matches, as rows of the aggregate a set write may change: <c>Order.Where(o =&gt; o.Paid)</c> said again of
///     the table's own entity, which <c>ExecuteDelete()</c> and <c>ExecuteUpdate(…)</c> then run over in one statement.
/// </summary>
/// <remarks>
///     A read face is read through a context of its own, which writes nothing, and joins what an aggregate only points at. Each filter is therefore
///     said of the aggregate member by member, a reference by the id it keeps. One that reads past the row, a navigation or a computed member with one in
///     it, can't be: then the ids it matches are read first, locked, and the write names them.
/// </remarks>
internal static class SetRows
{
    /// <summary><paramref name="query" />'s filters on <typeparamref name="T" />, or null when one of them reads what the aggregate does not hold.</summary>
    internal static IQueryable<T>? Of<[DynamicallyAccessedMembers(DataTrimming.Entity)] T, [DynamicallyAccessedMembers(DataTrimming.Entity)] TRead>(
        ModelQuery<TRead> query, DbContext context)
        where T : class
        where TRead : class
    {
        List<LambdaExpression> filters = [];
        var asked = ((IAskedQuery)query).Asked;
        while (asked is MethodCallExpression { Method: { Name: nameof(Queryable.Where), DeclaringType: var linq } } where && linq == typeof(Queryable))
        {
            if (((UnaryExpression)where.Arguments[1]).Operand is not LambdaExpression { Parameters.Count: 1 } filter)
            {
                return null;
            }

            filters.Insert(0, filter);
            asked = where.Arguments[0];
        }

        if (asked is not ConstantExpression)
        {
            return null; // cut, ordered or read across tenants: more than filters
        }

        var type = context.Model.FindEntityType(typeof(T))!;
        IQueryable<T> rows = context.Set<T>();
        foreach (var filter in filters)
        {
            var row = Expression.Parameter(typeof(T), filter.Parameters[0].Name);
            var said = new OfTheAggregate(filter.Parameters[0], row, type);
            var body = said.Visit(QueriedGetters.Inlined(filter).Body);
            if (said.ReadsPast)
            {
                return null;
            }

            rows = rows.Where(Expression.Lambda<Func<T, bool>>(body, row));
        }

        return rows;
    }

    private sealed class OfTheAggregate(ParameterExpression read, ParameterExpression row, IEntityType type) : ExpressionVisitor
    {
        /// <summary>Whether something the filter reads is not the row's own.</summary>
        internal bool ReadsPast { get; private set; }

        // `t.Provider == id`: the reference's own column.
        protected override Expression VisitBinary(BinaryExpression node)
        {
            if (node.NodeType is ExpressionType.Equal or ExpressionType.NotEqual
                && (Reference(node.Left, node.Right) ?? Reference(node.Right, node.Left)) is var (column, id))
            {
                return Expression.MakeBinary(node.NodeType, column, column.Type == id.Type ? id : Expression.Convert(id, column.Type));
            }

            return base.VisitBinary(node);
        }

        protected override Expression VisitMember(MemberExpression node) =>
            node.Expression == read ? Stored(node.Member.Name, node.Type) ?? Past(node) : base.VisitMember(node);

        // The row itself, handed to a method or compared: a read face, which the aggregate is not.
        protected override Expression VisitParameter(ParameterExpression node) => node == read ? Past(node) : node;

        private (Expression Column, Expression Id)? Reference(Expression navigation, Expression id)
        {
            if (navigation is not MemberExpression { Expression: var of, Member: PropertyInfo property } || of != read || Stored(property.Name, property.PropertyType) is not null)
            {
                return null;
            }

            if (type.FindProperty(property.Name + "Id") is not { } key)
            {
                return null;
            }

            if (id is ConstantExpression { Value: null })
            {
                return (StoredProperty.Of(row, key), Expression.Constant(null, key.ClrType));
            }

            return Bare(id.Type) == Bare(key.ClrType) ? (StoredProperty.Of(row, key), Visit(id)) : null;
        }

        // The member as the aggregate holds it, or its column where the aggregate keeps a reference there, or nothing of that name.
        private Expression? Stored(string name, Type of)
        {
            var member = type.FindProperty(name) ?? (IPropertyBase?)type.FindComplexProperty(name);
            if (member?.PropertyInfo is { } own && own.PropertyType == of)
            {
                return Expression.Property(row, own);
            }

            if (member is not IProperty column || Bare(column.ClrType) != Bare(of))
            {
                return null;
            }

            var stored = StoredProperty.Of(row, column);
            return column.ClrType == of ? stored : Expression.Convert(stored, of);
        }

        private DefaultExpression Past(Expression node)
        {
            ReadsPast = true;
            return Expression.Default(node.Type);
        }

        private static Type Bare(Type type) => Nullable.GetUnderlyingType(type) ?? type;
    }
}
