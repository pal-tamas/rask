using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Rask.Data;

/// <summary>
///     The unique indexes a predicate pins down: those every column of which — the tenant aside, which the filter
///     already pins — the predicate names, so a row it matches is one such an index can hold only once.
/// </summary>
internal static class MatchedIndexes
{
    /// <summary>The unique indexes of <paramref name="type" /> whose columns <paramref name="match" /> all names.</summary>
    internal static List<IIndex> Of(IEntityType? type, LambdaExpression match)
    {
        if (type is null)
        {
            return [];
        }

        var named = Named(match);
        return [.. type.GetIndexes().Where(index => index.IsUnique && Roots(index) is { Count: > 0 } roots && roots.All(named.Contains))];
    }

    /// <summary>
    ///     The unique index whose columns are exactly the ones <paramref name="match" /> names, the tenant aside: the key a
    ///     generated <c>CreateOrUpdate</c> finds by. Null when no index is.
    /// </summary>
    internal static IIndex? Exact(IEntityType? type, LambdaExpression match)
    {
        if (type is null)
        {
            return null;
        }

        var named = Named(match);
        return type.GetIndexes().FirstOrDefault(index =>
            index.IsUnique && Roots(index) is { Count: > 0 } roots && roots.Count == named.Count && roots.TrueForAll(named.Contains));
    }

    // The member of the aggregate each column comes from: a complex property's member is that property's.
    private static List<string> Roots(IIndex index) =>
        [.. index.Properties
            .Where(static p => !string.Equals(p.Name, Columns.TenantId, StringComparison.Ordinal))
            .Select(static p => RootOf(p))];

    private static string RootOf(IReadOnlyPropertyBase property)
    {
        var name = property.Name;
        for (var type = property.DeclaringType; type is IReadOnlyComplexType complex; type = complex.ComplexProperty.DeclaringType)
        {
            name = complex.ComplexProperty.Name;
        }

        return name;
    }

    // The aggregate's own members the predicate reads: `f.Stand`, and `f.Number` of `f.Number.Value`.
    private static HashSet<string> Named(LambdaExpression match)
    {
        var reader = new MemberReader(match.Parameters[0]);
        reader.Visit(match.Body);
        return reader.Names;
    }

    private sealed class MemberReader(ParameterExpression row) : ExpressionVisitor
    {
        internal HashSet<string> Names { get; } = new(StringComparer.Ordinal);

        protected override Expression VisitMember(MemberExpression node)
        {
            var inner = node;
            while (inner.Expression is MemberExpression outer)
            {
                inner = outer;
            }

            if (Unwrapped(inner.Expression) == row)
            {
                Names.Add(inner.Member.Name);
            }

            return base.VisitMember(node);
        }

        private static Expression? Unwrapped(Expression? expression) =>
            expression is UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.TypeAs } unary ? unary.Operand : expression;
    }
}
