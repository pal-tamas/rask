using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Rask.Wire;

namespace Rask.Data;

/// <summary>
///     Asks the database whether a row would break a unique rule the model declares — <c>IsUnique("…")</c> —
///     without relying on the index being there.
/// </summary>
/// <remarks>
///     <para>
///         For a schema Rask does not own. There, an index the model declares is a statement about a table
///         somebody else created, and the table may simply not have it: the save would then go through and
///         leave two rows where the rule says one. This runs the rule as a query instead, and answers with the
///         same failure the index's violation would have produced.
///     </para>
///     <para>
///         The query is built from the INDEX and asks exactly its columns: an index that names <c>TenantId</c> is
///         asked about the row's tenant, one that does not about every tenant's rows — the database's own index
///         would hold that way. Only the tenant filter is lifted for it; a soft-deleted row still counts. Three
///         things follow the way a database treats a unique index:
///     </para>
///     <list type="bullet">
///         <item>a NULL in any of the index's columns is not checked — NULLs do not collide;</item>
///         <item>an index filter that only says its own columns are NOT NULL counts as no filter, because of the line above;</item>
///         <item>an index filtered with <c>Where(…)</c> is asked over the rows its C# keeps, and a row it leaves out is not checked;</item>
///         <item>an index with any other filter is skipped: its condition is SQL, and guessing at it would refuse rows the database accepts.</item>
///     </list>
///     <para>
///         It is a check, not a lock: two saves at the same moment can both pass it. Where the index does exist
///         the database still has the last word, and that refusal is reported the same way.
///     </para>
/// </remarks>
internal static partial class DeclaredUniqueRules
{
    // Captured from a real expression, as the tenant filter's readers are, then opened to its definition.
    private static readonly MethodInfo ExistsMethod =
        ((MethodCallExpression)((Expression<Func<DbContext, Task<bool>>>)(c => AnyOfAsync<object>(c, null!, default))).Body)
        .Method.GetGenericMethodDefinition();

    private static readonly char[] Quoting = ['[', ']', '"', '`', '(', ')'];
    private static readonly string[] And = [" AND "];

    /// <summary>
    ///     The failures a row of <paramref name="entityType" /> holding <paramref name="valueOf" /> would cause:
    ///     one for each declared unique rule another row already satisfies.
    /// </summary>
    /// <param name="context">The context to ask through — its filters decide which rows count.</param>
    /// <param name="entityType">The entity the row is of.</param>
    /// <param name="valueOf">The row's value for a property of that entity, by name.</param>
    /// <param name="selfKey">The row's own primary key, so it does not collide with itself; null for a new row.</param>
    /// <param name="cancellationToken">Cancels the queries.</param>
    /// <remarks><paramref name="valueOf" /> answers for every property, so a filtered rule's own row is read through it too.</remarks>
    internal static async Task<IReadOnlyList<FieldFailure>> CheckAsync(
        DbContext context,
        IEntityType entityType,
        Func<string, object?> valueOf,
        IReadOnlyList<object?>? selfKey,
        CancellationToken cancellationToken)
    {
        List<FieldFailure>? failures = null;

        foreach (var index in Rules(entityType))
        {
            if (await TakenAsync(context, entityType, index, valueOf, selfKey, cancellationToken, rowValueOf: valueOf).ConfigureAwait(false))
            {
                (failures ??= []).Add(UniqueViolation.FailureOf(
                    index, [""], await NamedAsync(entityType, index, valueOf, selfKey, cancellationToken).ConfigureAwait(false)));
            }
        }

        return failures ?? [];
    }

    /// <summary>
    ///     Whether another row already holds what <paramref name="valueOf" /> gives for <paramref name="rule" />'s
    ///     columns. False without a query when any of them is NULL, or when <paramref name="rowValueOf" /> says the row is one
    ///     a filtered rule leaves out.
    /// </summary>
    /// <remarks>
    ///     <c>rowValueOf</c> is the row's value for ANY property, when it is known: a <c>Where(…)</c> rule then asks
    ///     whether the row is one it keeps. Null when only the index's own columns are known — the row is then taken as kept.
    /// </remarks>
    internal static async Task<bool> TakenAsync(
        DbContext context,
        IEntityType entityType,
        IIndex rule,
        Func<string, object?> valueOf,
        IReadOnlyList<object?>? selfKey,
        CancellationToken cancellationToken,
        Func<string, object?>? rowValueOf = null) =>
        Kept(rule, rowValueOf) &&
        Predicate(entityType, rule, valueOf, selfKey) is { } taken &&
        await ExistsAsync(context, entityType.ClrType, taken, cancellationToken)
            .ConfigureAwait(false);

    /// <summary>
    ///     What a rule another row already satisfies says about a row holding <paramref name="valueOf" />: the row it
    ///     collides with named, for a rule declared <c>IsUnique(taken =&gt; …)</c> (<see cref="UniqueNaming" />).
    /// </summary>
    internal static Task<string> NamedAsync(
        IReadOnlyEntityType entityType,
        IIndex rule,
        Func<string, object?> valueOf,
        IReadOnlyList<object?>? selfKey,
        CancellationToken cancellationToken) =>
        UniqueNaming.NamedAsync(rule, property => valueOf(property.Name), SelfOf(entityType, selfKey), cancellationToken);

    private static List<(IReadOnlyProperty, object?)>? SelfOf(IReadOnlyEntityType entityType, IReadOnlyList<object?>? selfKey) =>
        selfKey is not null && entityType.FindPrimaryKey() is { } key && key.Properties.Count == selfKey.Count
            ? [.. key.Properties.Select((p, i) => (p, selfKey[i]))]
            : null;

    /// <summary>The unique rules of <paramref name="entityType" /> that can be asked as a query.</summary>
    internal static IEnumerable<IIndex> Rules(IEntityType entityType) =>
        entityType.GetIndexes().Where(static index =>
            index.IsUnique &&
            index.FindAnnotation(UniqueViolation.Annotation)?.Value is string &&
            IndexProperties.Scalars<IProperty>(index.Properties) is not null &&
            (FilteredRows.Of(index) is not null || OnlyRulesOutItsOwnNulls(index)));

    /// <summary>Whether a row <paramref name="valueOf" /> describes is one <paramref name="rule" /> holds.</summary>
    /// <param name="rule">The rule.</param>
    /// <param name="valueOf">The row's value for any property, or null when it is not known — then it is.</param>
    internal static bool Kept(IIndex rule, Func<string, object?>? valueOf) =>
        valueOf is null || FilteredRows.Of(rule) is not { } rows || FilteredRows.Keeps(rows, valueOf);

    // "[TenantId] IS NOT NULL", "(\"Name\" IS NOT NULL AND \"TenantId\" IS NOT NULL)" — and nothing else.
    private static bool OnlyRulesOutItsOwnNulls(IIndex index)
    {
        if (index.GetFilter() is not { Length: > 0 } filter)
        {
            return true;
        }

        var store = StoreObjectIdentifier.Create(index.DeclaringEntityType, StoreObjectType.Table);
        var columns = index.Properties.OfType<IProperty>()
            .Select(p => store is { } table ? p.GetColumnName(table) : p.GetColumnName())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var plain = string.Concat(filter.Split(Quoting)).Trim();

        return plain.Split(And, StringSplitOptions.TrimEntries).All(term =>
            term.EndsWith(" IS NOT NULL", StringComparison.OrdinalIgnoreCase) &&
            columns.Contains(term[..^" IS NOT NULL".Length].Trim()));
    }

    // The lambda the duplicate check runs: every indexed column equals its value and the key is not this row's own, or
    // null when a value is NULL and nothing can collide.
    private static LambdaExpression? Predicate(
        IEntityType entityType, IIndex index, Func<string, object?> valueOf, IReadOnlyList<object?>? selfKey)
    {
        if (IndexProperties.Scalars<IProperty>(index.Properties) is not { } properties)
        {
            return null;
        }

        var row = Expression.Parameter(entityType.ClrType, "row");
        Expression? same = null;

        foreach (var property in properties)
        {
            if (valueOf(property.Name) is not { } value)
            {
                return null;
            }

            if (Same(row, property, value) is not { } equal)
            {
                return null;
            }

            same = same is null ? equal : Expression.AndAlso(same, equal);
        }

        if (same is null)
        {
            return null;
        }

        // Another row counts only when the filtered index holds it.
        if (FilteredRows.Of(index) is { } rows)
        {
            same = Expression.AndAlso(same, FilteredRows.On(rows, row));
        }

        if (selfKey is not null && entityType.FindPrimaryKey() is { } key && key.Properties.Count == selfKey.Count)
        {
            Expression? self = null;
            for (var i = 0; i < key.Properties.Count; i++)
            {
                if (Same(row, key.Properties[i], selfKey[i]) is not { } equal)
                {
                    return null;
                }

                self = self is null ? equal : Expression.AndAlso(self, equal);
            }

            same = Expression.AndAlso(same, Expression.Not(self!));
        }

        return Expression.Lambda(same, row);
    }

    // Null for a type with no equality operator: the rule then cannot be asked here, and is left to the database.
    private static BinaryExpression? Same(ParameterExpression row, IProperty property, object? value)
    {
        try
        {
            return Expression.Equal(StoredProperty.Of(row, property), QueryParameter.Of(value, property.ClrType));
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    [UnconditionalSuppressMessage("Trimming", "IL2060",
        Justification = "The type argument is an entity type of the context's model, which EF Core already roots.")]
    [UnconditionalSuppressMessage("AOT", "IL3050",
        Justification = "As above: a mapped entity type, always a reference type.")]
    private static Task<bool> ExistsAsync(
        DbContext context, Type clrType, LambdaExpression taken, CancellationToken cancellationToken) =>
        (Task<bool>)ExistsMethod.MakeGenericMethod(clrType).Invoke(null, [context, taken, cancellationToken])!;

    // The index's own columns decide whose rows count — a TenantId among them pins the row's tenant — so the
    // tenant filter is lifted; a soft-deleted row still counts the way the database's index counts it.
    private static Task<bool> AnyOfAsync<[DynamicallyAccessedMembers(DataTrimming.Entity)] TEntity>(
        DbContext context, LambdaExpression taken, CancellationToken cancellationToken)
        where TEntity : class =>
        context.Set<TEntity>()
            .AsNoTracking()
            .IgnoreQueryFilters([ModelBuilderExtensions.TenantFilter])
            .AnyAsync((Expression<Func<TEntity, bool>>)taken, cancellationToken);
}
