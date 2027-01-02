using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Reflection;
using Microsoft.EntityFrameworkCore;

namespace Rask.Data;

/// <summary>
///     Marks a query that lifts the tenant filter — <c>IgnoreQueryFilters()</c>, a test's or a framework check's, and
///     <c>Query.Across(reason)</c> — so the read guard (<see cref="TenantReadGuard" />) stands aside for exactly that
///     query and no other.
/// </summary>
/// <remarks>
///     <para>
///         The mark is a query tag, <see cref="Tag" />, added as the query is compiled: once per query shape, never per
///         run. EF Core writes it as the first comment line of the SQL, and the guard reads it there as the command is
///         executed. A query compiled once and run in another flow keeps its mark, which an ambient flag would lose.
///     </para>
///     <para>
///         <c>IgnoreQueryFilters(keys)</c> is marked only when its keys name the tenant filter; when they cannot be read
///         as the query is compiled it is marked all the same, so a query that may have lifted the filter is never
///         checked as one that kept it.
///     </para>
/// </remarks>
internal static class UnfilteredReads
{
    /// <summary>The tag the query is marked with.</summary>
    internal const string Tag = "rask:tenant-unfiltered";

    private const string Marker = "-- " + Tag;

    private static readonly MethodInfo TagWith =
        ((MethodCallExpression)((Expression<Func<IQueryable<object>, IQueryable<object>>>)(q => q.TagWith(Tag))).Body)
        .Method.GetGenericMethodDefinition();

    /// <summary><paramref name="query" />, with every lift of the tenant filter in it followed by the tag.</summary>
    internal static Expression Mark(Expression query) => new Tagger().Visit(query);

    /// <summary><paramref name="sql" /> without the tag's line, for SQL written out rather than run (a migration's).</summary>
    internal static string Untagged(string sql)
    {
        var at = sql.IndexOf(Marker, StringComparison.Ordinal);
        if (at < 0)
        {
            return sql;
        }

        var end = sql.IndexOf('\n', at);
        var cut = end < 0 ? sql[..at] : sql.Remove(at, end + 1 - at);
        return at == 0 ? cut.TrimStart('\r', '\n') : cut;
    }

    /// <summary>Whether <paramref name="sql" />'s leading comment lines carry the tag.</summary>
    internal static bool IsMarked(string sql)
    {
        var at = 0;
        while (sql.AsSpan(at).StartsWith("--", StringComparison.Ordinal))
        {
            var end = sql.IndexOf('\n', at);
            var line = (end < 0 ? sql.AsSpan(at) : sql.AsSpan(at, end - at)).TrimEnd('\r');
            if (line.SequenceEqual(Marker))
            {
                return true;
            }

            if (end < 0)
            {
                return false;
            }

            at = end + 1;
        }

        return false;
    }

    private sealed class Tagger : ExpressionVisitor
    {
        private static bool LiftsTheTenant(MethodCallExpression call) =>
            call.Method.DeclaringType == typeof(EntityFrameworkQueryableExtensions)
            && string.Equals(call.Method.Name, nameof(EntityFrameworkQueryableExtensions.IgnoreQueryFilters), StringComparison.Ordinal)
            && (call.Arguments.Count == 1
                || call.Arguments[1] is not ConstantExpression { Value: IEnumerable<string> keys }
                || keys.Contains(ModelBuilderExtensions.TenantFilter, StringComparer.Ordinal));

        // TagWith<T> asks nothing of T, and T is the element type the query already reads.
        [UnconditionalSuppressMessage("Trimming", "IL2060", Justification = "TagWith<T> has no requirements on T; T is the query's own element type.")]
        [UnconditionalSuppressMessage("AOT", "IL3050", Justification = "As above: T is the query's own element type, already instantiated by the query.")]
        protected override Expression VisitMethodCall(MethodCallExpression node)
        {
            var visited = base.VisitMethodCall(node);
            return visited is MethodCallExpression call && LiftsTheTenant(call)
                ? Expression.Call(TagWith.MakeGenericMethod(call.Method.GetGenericArguments()[0]), call, Expression.Constant(Tag))
                : visited;
        }
    }
}
