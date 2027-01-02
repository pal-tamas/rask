using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Rask.Data;

internal static partial class DeclaredUniqueRules
{
    /// <summary>How many rows one query of <see cref="MaybeTakenAsync" /> asks about.</summary>
    /// <remarks>
    ///     Each column's values go as one list: one parameter on SQL Server and PostgreSQL, one parameter per value on
    ///     SQLite, whose limit (32,766) a chunk stays far below for an index of up to sixteen columns.
    /// </remarks>
    internal const int RowsPerQuery = 2000;

    // Captured from real expressions, as ExistsMethod is, then opened to their definitions.
    private static readonly MethodInfo HeldMethod =
        ((MethodCallExpression)((Expression<Func<DbContext, Task<List<object?[]>>>>)(c => HeldOfAsync<object>(c, null!, null!, null!, default))).Body)
        .Method.GetGenericMethodDefinition();

    private static readonly MethodInfo ContainsMethod =
        ((MethodCallExpression)((Expression<Func<IEnumerable<object>, object, bool>>)((values, value) => values.Contains(value))).Body)
        .Method.GetGenericMethodDefinition();

    /// <summary>
    ///     Which of <paramref name="rows" /> a stored row may already hold <paramref name="rule" />'s values for — asked
    ///     as one query per <see cref="RowsPerQuery" /> rows, not one per row.
    /// </summary>
    /// <param name="context">The context to ask through.</param>
    /// <param name="entityType">The entity the rows are of.</param>
    /// <param name="rule">The rule, kept by every row and with no NULL among any row's values for it.</param>
    /// <param name="rows">Each row's value for a property, by name.</param>
    /// <param name="cancellationToken">Cancels the queries.</param>
    /// <returns>Per row, whether it is worth asking on its own (<see cref="TakenAsync" />); a row marked false is free.</returns>
    /// <remarks>
    ///     A row is marked when a stored row's values match its own as a case- and trailing-space-blind collation compares
    ///     them; the row's own stored self matches too, which <see cref="TakenAsync" /> then leaves out by its key. A stored
    ///     row the database returned but no row here matches that way — an accent-blind collation, a value object compared
    ///     by its own case — marks every row of its chunk, so nothing the per-row query would find is lost.
    /// </remarks>
    internal static async Task<bool[]> MaybeTakenAsync(
        DbContext context,
        IEntityType entityType,
        IIndex rule,
        IReadOnlyList<Func<string, object?>> rows,
        CancellationToken cancellationToken)
    {
        var maybe = new bool[rows.Count];

        // The same types answer for every row: a rule TakenAsync cannot ask is not asked here either.
        if (rows.Count == 0 ||
            Predicate(entityType, rule, rows[0], selfKey: null) is null ||
            IndexProperties.Scalars<IProperty>(rule.Properties) is not { } properties)
        {
            return maybe;
        }

        for (var start = 0; start < rows.Count; start += RowsPerQuery)
        {
            var count = Math.Min(RowsPerQuery, rows.Count - start);
            var asked = new List<object?[]>(count);
            for (var i = 0; i < count; i++)
            {
                asked.Add(ValuesOf(properties, rows[start + i]));
            }

            var held = await HeldAsync(context, entityType, rule, properties, asked, cancellationToken).ConfigureAwait(false);
            if (held.Count == 0)
            {
                continue;
            }

            var stored = held.ToHashSet(LooseValues.Instance);
            var matched = asked.ToHashSet(LooseValues.Instance);
            var unexplained = held.Exists(values => !matched.Contains(values));

            for (var i = 0; i < count; i++)
            {
                maybe[start + i] = unexplained || stored.Contains(asked[i]);
            }
        }

        return maybe;
    }

    private static object?[] ValuesOf(IProperty[] properties, Func<string, object?> valueOf)
    {
        var values = new object?[properties.Length];
        for (var i = 0; i < values.Length; i++)
        {
            values[i] = valueOf(properties[i].Name);
        }

        return values;
    }

    // The stored rows whose every rule column is among the chunk's values for it (a superset of the exact tuples, for
    // a rule of several columns), read back as those columns' values.
    [UnconditionalSuppressMessage("Trimming", "IL2060",
        Justification = "Enumerable.Contains and the query are closed over mapped property and entity types, which EF Core already roots.")]
    [UnconditionalSuppressMessage("AOT", "IL3050",
        Justification = "As above: the arrays and generic methods are of a mapped property's or entity's type.")]
    private static Task<List<object?[]>> HeldAsync(
        DbContext context,
        IEntityType entityType,
        IIndex rule,
        IProperty[] properties,
        List<object?[]> asked,
        CancellationToken cancellationToken)
    {
        var row = Expression.Parameter(entityType.ClrType, "row");
        Expression? among = null;

        for (var column = 0; column < properties.Length; column++)
        {
            var property = properties[column];
            var values = Array.CreateInstance(property.ClrType, asked.Count);
            for (var i = 0; i < asked.Count; i++)
            {
                values.SetValue(asked[i][column], i);
            }

            var contains = Expression.Call(
                ContainsMethod.MakeGenericMethod(property.ClrType),
                QueryParameter.Of(values, values.GetType()),
                StoredProperty.Of(row, property));
            among = among is null ? contains : Expression.AndAlso(among, contains);
        }

        if (among is null)
        {
            return Task.FromResult(new List<object?[]>());
        }

        // Another row counts only when the filtered index holds it.
        if (FilteredRows.Of(rule) is { } kept)
        {
            among = Expression.AndAlso(among, FilteredRows.On(kept, row));
        }

        var columns = Expression.NewArrayInit(
            typeof(object), properties.Select(property => Expression.Convert(StoredProperty.Of(row, property), typeof(object))));

        return (Task<List<object?[]>>)HeldMethod.MakeGenericMethod(entityType.ClrType)
            .Invoke(null, [context, entityType, Expression.Lambda(among, row), Expression.Lambda(columns, row), cancellationToken])!;
    }

    // As AnyOfAsync: the index's own columns decide whose rows count, so the tenant filter is lifted.
    private static Task<List<object?[]>> HeldOfAsync<[DynamicallyAccessedMembers(DataTrimming.Entity)] TEntity>(
        DbContext context, IEntityType type, LambdaExpression among, LambdaExpression columns, CancellationToken cancellationToken)
        where TEntity : class =>
        ISharedRow.SetOf<TEntity>(context, type)
            .AsNoTracking()
            .IgnoreQueryFilters([ModelBuilderExtensions.TenantFilter])
            .Where((Expression<Func<TEntity, bool>>)among)
            .Select((Expression<Func<TEntity, object?[]>>)columns)
            .ToListAsync(cancellationToken);

    // Text equal as a case- and trailing-space-blind collation compares it, anything else by its own Equals. It only
    // narrows which rows are asked one by one, so being looser than the database costs a query, never a failure.
    private sealed class LooseValues : IEqualityComparer<object?[]>
    {
        internal static readonly LooseValues Instance = new();

        public bool Equals(object?[]? x, object?[]? y)
        {
            if (ReferenceEquals(x, y))
            {
                return true;
            }

            if (x is null || y is null || x.Length != y.Length)
            {
                return false;
            }

            for (var i = 0; i < x.Length; i++)
            {
                if (!Alike(x[i], y[i]))
                {
                    return false;
                }
            }

            return true;
        }

        public int GetHashCode(object?[] obj)
        {
            var hash = new HashCode();
            foreach (var value in obj)
            {
                hash.Add(value is string text ? StringComparer.OrdinalIgnoreCase.GetHashCode(text.TrimEnd()) : value?.GetHashCode() ?? 0);
            }

            return hash.ToHashCode();
        }

        private static bool Alike(object? x, object? y) =>
            x is string a && y is string b
                ? string.Equals(a.TrimEnd(), b.TrimEnd(), StringComparison.OrdinalIgnoreCase)
                : object.Equals(x, y);
    }
}
