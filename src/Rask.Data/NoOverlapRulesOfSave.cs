using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata;
using Rask.Wire;

namespace Rask.Data;

/// <summary>
///     Asks, before a save, whether a row it writes would break an exclusive range's rule — so the refusal is the
///     rule's message under its field, on every provider, before the database is asked to write anything.
/// </summary>
/// <remarks>
///     <para>
///         The same question the database's rule asks: a row of the same key whose range overlaps the new one, among the
///         rows the rule holds (its <c>ExclusiveWhen</c> condition; a soft-deleted row is filtered out by the soft delete's own filter).
///         The tenant filter is lifted, as the rule's own columns decide whose rows count. A row this save changes or
///         deletes is asked as the save leaves it, not as the database still holds it — two bookings swapped in one save
///         are no conflict.
///     </para>
///     <para>
///         What stood may stand: only a new row is asked, and a changed one whose change is to the rule — its key, its
///         range, or whether the rule holds it at all. A stored row that already overlaps another is left as it is while
///         nothing of the rule's changes on it, as the database's own check leaves it (<see cref="NoOverlapSql" />).
///     </para>
///     <para>
///         A check, not a lock: two saves at the same moment can both pass it, and the database's rule then has the last
///         word, answered with the same failure (<see cref="NoOverlapViolation" />).
///     </para>
/// </remarks>
internal static class NoOverlapRulesOfSave
{
    private static readonly MethodInfo FirstMethod =
        ((MethodCallExpression)((Expression<Func<DbContext, Task<object?>>>)(c => FirstOfAsync<object>(c, null!, default))).Body)
        .Method.GetGenericMethodDefinition();

    private static readonly MethodInfo ReadableMethod =
        ((MethodCallExpression)((Expression<Func<DbContext, Task<object?>>>)(c => ReadableOfAsync<object>(c, null!, default))).Body)
        .Method.GetGenericMethodDefinition();

    private static readonly MethodInfo EfProperty = typeof(EF).GetMethod(nameof(EF.Property))!;

    private static readonly MethodInfo AnyOf = typeof(Enumerable).GetMethods()
        .Single(static m => string.Equals(m.Name, nameof(Enumerable.Any), StringComparison.Ordinal) && m.GetParameters().Length == 2);

    /// <summary>The rows the save adds or changes that a rule holds, with the rules each is asked about.</summary>
    internal static List<(EntityEntry Row, List<NoOverlapRule> Rules)> Touched(DbContext context)
    {
        var touched = new List<(EntityEntry, List<NoOverlapRule>)>();
        foreach (var entry in context.ChangeTracker.Entries())
        {
            if (entry.State is EntityState.Added or EntityState.Modified &&
                entry.Metadata.GetAllBaseTypesInclusive().SelectMany(NoOverlapRule.Of).ToList() is { Count: > 0 } rules)
            {
                touched.Add((entry, rules));
            }
        }

        return touched;
    }

    /// <summary>
    ///     The failures the rows would cause: one per row and rule another row already overlaps, naming that row — its
    ///     aggregate's title (<see cref="RowTitle" />) and its period.
    /// </summary>
    /// <param name="context">The context to ask through.</param>
    /// <param name="rows">What <see cref="Touched" /> found.</param>
    /// <param name="valueOf">A row's value for a property of its own, as the save writes it.</param>
    /// <param name="placeOf">Where the row sits on its aggregate's form: <c>""</c> for a root.</param>
    /// <param name="cancellationToken">Cancels the queries.</param>
    /// <param name="store">
    ///     The context the stored rows are asked through, when not <paramref name="context" />: a fresh one, after the
    ///     database refused the save <paramref name="context" /> tried.
    /// </param>
    internal static async Task<List<FieldFailure>> FailuresAsync(
        DbContext context,
        List<(EntityEntry Row, List<NoOverlapRule> Rules)> rows,
        Func<EntityEntry, string, object?> valueOf,
        Func<EntityEntry, string> placeOf,
        CancellationToken cancellationToken,
        DbContext? store = null)
    {
        var failures = new List<FieldFailure>();
        foreach (var (row, rules) in rows)
        {
            foreach (var rule in rules)
            {
                if (!Asks(row, rule) || Held(row, rule, valueOf) is not { } held)
                {
                    continue;
                }

                // A row of the same save it overlaps, else one stored already: named by the aggregate that holds it.
                var at = rows.FindIndex(other => !ReferenceEquals(other.Row, row) && other.Rules.Contains(rule) && Held(other.Row, rule, valueOf) is { } theirs && held.Overlaps(theirs));
                string? said = null;
                if (at >= 0)
                {
                    var mate = rows[at].Row;
                    said = await SaidAsync(
                        store ?? context, RowPath.RootOf(context, mate)?.Entity ?? mate.Entity, mate.ComplexProperty(rule.Field).CurrentValue, rule, cancellationToken).ConfigureAwait(false);
                }
                else if (await TakenAsync(store ?? context, context, row, rule, held, cancellationToken).ConfigureAwait(false) is { } stored)
                {
                    said = await SaidAsync(
                        store ?? context, stored.Holder, row.Metadata.FindComplexProperty(rule.Field)?.GetGetter().GetClrValue(stored.Row), rule, cancellationToken).ConfigureAwait(false);
                }

                if (said is not null)
                {
                    failures.Add(NoOverlapViolation.FailureOf(rule, [placeOf(row)], said));
                }
            }
        }

        return failures;
    }

    /// <summary>
    ///     What <paramref name="row" /> holds for <paramref name="rule" />, its values read through <paramref name="valueOf" />
    ///     — or null when the rule does not hold it: a key part that is null, a row its condition leaves out, a
    ///     soft-deleted row, or an empty range.
    /// </summary>
    internal static Span? Held(EntityEntry row, NoOverlapRule rule, Func<EntityEntry, string, object?> valueOf) =>
        Held(row, rule, valueOf, original: false);

    /// <summary>
    ///     The condition, over a row's <paramref name="from" /> and <paramref name="to" />, that its range is not empty and
    ///     overlaps <paramref name="held" />'s: half-open — or holding its end, when <paramref name="inclusive" /> — and a
    ///     null end open.
    /// </summary>
    internal static Expression Overlapping(Expression from, Expression to, Span held, bool inclusive = false)
    {
        Expression open = Nullable(to.Type) == to.Type ? Expression.Equal(to, Expression.Constant(null, to.Type)) : Expression.Constant(false);

        // Not empty, and not after the held row's end nor ending before its start.
        Expression overlapping = Expression.OrElse(open, Before(from, to, inclusive));
        if (held.To is not null)
        {
            overlapping = Expression.AndAlso(overlapping, Before(from, QueryParameter.Of(held.To, to.Type), inclusive));
        }

        return Expression.AndAlso(overlapping, Expression.OrElse(open, Before(QueryParameter.Of(held.From, from.Type), to, inclusive)));
    }

    // A new row is asked; a changed one only when the change is the rule's — its key or its range changed, or the rule
    // did not hold the row before (a filter it entered, a key that was null, a soft delete undone). What stood may stand.
    private static bool Asks(EntityEntry row, NoOverlapRule rule) =>
        row.State == EntityState.Added ||
        rule.KeyPaths.Append(rule.FromPath).Append(rule.ToPath).Any(path => Changed(row, path)) ||
        Held(row, rule, static (entry, name) => entry.Property(name).OriginalValue, original: true) is null;

    private static bool Changed(EntityEntry row, string path)
    {
        var dot = path.IndexOf('.', StringComparison.Ordinal);
        var property = dot < 0 ? row.Property(path) : row.ComplexProperty(path[..dot]).Property(path[(dot + 1)..]);
        return property.IsModified && !Equals(property.OriginalValue, property.CurrentValue);
    }

    private static Span? Held(EntityEntry row, NoOverlapRule rule, Func<EntityEntry, string, object?> valueOf, bool original)
    {
        var keys = rule.KeyPaths.Select(path => Value(row, path, valueOf, original)).ToArray();
        var from = Value(row, rule.FromPath, valueOf, original);
        var to = Value(row, rule.ToPath, valueOf, original);
        if (keys.Any(static k => k is null) || from is null ||
            (ConventionRegistry.Has(row.Metadata.ClrType, TraitSet.SoftDelete) && row.Metadata.FindProperty(Columns.DeletedAt) is not null &&
             valueOf(row, Columns.DeletedAt) is not null) ||
            (NoOverlapRows.Of(row.Metadata.ClrType, rule.Name) is { } kept && !FilteredRows.Keeps(kept, name => valueOf(row, name))))
        {
            return null;
        }

        var span = new Span(keys, (IComparable)from, to as IComparable, rule.Inclusive);
        return span.Empty ? null : span;
    }

    private static object? Value(EntityEntry row, string path, Func<EntityEntry, string, object?> valueOf, bool original)
    {
        var dot = path.IndexOf('.', StringComparison.Ordinal);
        if (dot < 0)
        {
            return valueOf(row, path);
        }

        var complex = row.ComplexProperty(path[..dot]);
        var member = complex.Property(path[(dot + 1)..]);
        if (original)
        {
            return member.OriginalValue;
        }

        return complex.CurrentValue is null ? null : member.CurrentValue;
    }

    // "This period overlaps Ada, 3/1/2026 – open-ended.": the row's title, and its period as the reader reads one.
    private static async Task<string> SaidAsync(DbContext store, object holder, object? range, NoOverlapRule rule, CancellationToken cancellationToken) =>
        ModelSentences.OverlapsWith(await TitleAsync(store, holder, cancellationToken).ConfigureAwait(false), Period(range, rule));

    // The holder's title (RowTitle); a `[Title] BelongsTo<X>` names it by X's own title, X read once by its key through
    // `store` and the tenant in flight. An id no row of X answers to — gone, another tenant's — says the holder's type name.
    [UnconditionalSuppressMessage("Trimming", "IL2060",
        Justification = "The type argument is an entity type of the context's model, which EF Core already roots.")]
    [UnconditionalSuppressMessage("AOT", "IL3050",
        Justification = "As above: a mapped entity type, always a reference type.")]
    private static async Task<string> TitleAsync(DbContext store, object holder, CancellationToken cancellationToken)
    {
        if (RowTitle.Member(holder.GetType()) is not { } member || RowTitle.Referenced(member.PropertyType) is not { } target)
        {
            return RowTitle.Of(holder);
        }

        if (member.GetValue(holder) is not IHeldReference { Key: { } key } ||
            store.Model.GetEntityTypes().FirstOrDefault(e => e.ClrType == target && !e.HasSharedClrType) is not { } type ||
            type.FindPrimaryKey()?.Properties is not [{ } id] || id.IsShadowProperty())
        {
            return DisplayNames.Of(holder.GetType());
        }

        var x = Expression.Parameter(type.ClrType, "x");
        var where = Expression.Lambda(Expression.Equal(StoredProperty.Of(x, id), QueryParameter.Of(key, id.ClrType)), x);
        return await ((Task<object?>)ReadableMethod.MakeGenericMethod(type.ClrType).Invoke(null, [store, where, cancellationToken])!).ConfigureAwait(false) is { } named
            ? RowTitle.Of(named)
            : DisplayNames.Of(holder.GetType());
    }

    // A value object of Rask's as Format.Value writes it; any other range by the two ends the rule reads.
    [UnconditionalSuppressMessage("Trimming", "IL2075",
        Justification = "A complex property's CLR type, whose properties EF Core already keeps to materialise it.")]
    private static string Period(object? range, NoOverlapRule rule)
    {
        if (range is Rask.Values.Value value)
        {
            return Format.Value(value);
        }

        object? End(string path) => range?.GetType().GetProperty(path[(path.IndexOf('.', StringComparison.Ordinal) + 1)..])?.GetValue(range);
        return RowTitle.Span(End(rule.FromPath), End(rule.ToPath));
    }

    // The stored row the held range overlaps, and the aggregate that holds it — or null when none does.
    // Asked through `store`; the rows `context`'s save changes or deletes are left out, asked as the save leaves them.
    private static async Task<(object Row, object Holder)?> TakenAsync(
        DbContext store, DbContext context, EntityEntry row, NoOverlapRule rule, Span held, CancellationToken cancellationToken)
    {
        var type = row.Metadata;
        var x = Expression.Parameter(type.ClrType, "x");
        Expression taken = Expression.Constant(true);
        for (var i = 0; i < rule.KeyPaths.Count; i++)
        {
            var member = Member(x, type, rule.KeyPaths[i]);
            taken = Expression.AndAlso(taken, Expression.Equal(member, QueryParameter.Of(held.Keys[i], member.Type)));
        }

        taken = Expression.AndAlso(taken, Overlapping(Member(x, type, rule.FromPath), Member(x, type, rule.ToPath), held, rule.Inclusive));

        if (NoOverlapRows.Of(type.ClrType, rule.Name) is { } kept)
        {
            taken = Expression.AndAlso(taken, FilteredRows.On(kept, x));
        }

        // The row itself, and every row this save changes or deletes, is asked as the save leaves it — not here.
        foreach (var other in context.ChangeTracker.Entries()
                     .Where(e => e.State is EntityState.Modified or EntityState.Deleted && type.IsAssignableFrom(e.Metadata)))
        {
            taken = Expression.AndAlso(taken, Expression.Not(Self(x, type, other)));
        }

        if (await FirstAsync(store, type, Expression.Lambda(taken, x), cancellationToken).ConfigureAwait(false) is not { } stored)
        {
            return null;
        }

        return (stored, await HolderAsync(store, type, stored, cancellationToken).ConfigureAwait(false) ?? stored);
    }

    // The aggregate a stored row sits in — the row itself when it is one — asked up the navigations that hold it; null
    // when a step cannot be asked (a shadow key, a row no navigation holds).
    [UnconditionalSuppressMessage("Trimming", "IL2060",
        Justification = "EF.Property and Enumerable.Any made over a mapped entity type, which EF Core already roots.")]
    [UnconditionalSuppressMessage("AOT", "IL3050",
        Justification = "EF.Property and Enumerable.Any made over a mapped entity type, always a reference type.")]
    private static async Task<object?> HolderAsync(DbContext context, IEntityType type, object row, CancellationToken cancellationToken)
    {
        for (var depth = 0; depth < 4; depth++)
        {
            if (row is IAggregate)
            {
                return row;
            }

            var key = type.FindPrimaryKey()?.Properties;
            if (key is null || key.Any(static k => k.IsShadowProperty()) ||
                type.GetForeignKeys().Select(static k => k.PrincipalToDependent).OfType<INavigation>().FirstOrDefault() is not { } navigation)
            {
                return null;
            }

            var owner = navigation.DeclaringEntityType;
            var p = Expression.Parameter(owner.ClrType, "p");
            var held = Expression.Call(EfProperty.MakeGenericMethod(navigation.ClrType), p, Expression.Constant(navigation.Name));
            Expression holds;
            if (navigation.IsCollection)
            {
                var c = Expression.Parameter(type.ClrType, "c");
                holds = Expression.Call(AnyOf.MakeGenericMethod(type.ClrType), held, Expression.Lambda(Same(c, key, row), c));
            }
            else
            {
                holds = Same(held, key, row);
            }

            if (await FirstAsync(context, owner, Expression.Lambda(holds, p), cancellationToken).ConfigureAwait(false) is not { } found)
            {
                return null;
            }

            (type, row) = (owner, found);
        }

        return null;
    }

    // The child expression is the row: its key equal to the row's.
    private static Expression Same(Expression child, IReadOnlyList<IProperty> key, object row) =>
        key.Select(k => (Expression)Expression.Equal(StoredProperty.Of(child, k), QueryParameter.Of(k.GetGetter().GetClrValue(row), k.ClrType)))
            .Aggregate(Expression.AndAlso);

    [UnconditionalSuppressMessage("Trimming", "IL2060",
        Justification = "The type argument is an entity type of the context's model, which EF Core already roots.")]
    [UnconditionalSuppressMessage("AOT", "IL3050",
        Justification = "As above: a mapped entity type, always a reference type.")]
    private static Task<object?> FirstAsync(DbContext context, IEntityType type, LambdaExpression where, CancellationToken cancellationToken) =>
        (Task<object?>)FirstMethod.MakeGenericMethod(type.ClrType).Invoke(null, [context, where, cancellationToken])!;

    private static Expression Self(ParameterExpression x, IEntityType type, EntityEntry row)
    {
        Expression same = Expression.Constant(true);
        foreach (var key in type.FindPrimaryKey()!.Properties)
        {
            same = Expression.AndAlso(same, Expression.Equal(
                StoredProperty.Of(x, key), QueryParameter.Of(row.Property(key.Name).OriginalValue, key.ClrType)));
        }

        return same;
    }

    // A property of the row (EF.Property, so a private one too), or a member of one of its value objects.
    [UnconditionalSuppressMessage("Trimming", "IL2075",
        Justification = "A complex property's CLR type, whose properties EF Core already keeps to materialise it.")]
    private static Expression Member(ParameterExpression x, IEntityType type, string path)
    {
        var dot = path.IndexOf('.', StringComparison.Ordinal);
        if (dot < 0)
        {
            return StoredProperty.Of(x, type.FindProperty(path)!);
        }

        var complex = type.FindComplexProperty(path[..dot])!;
        var holder = Expression.Property(x, complex.PropertyInfo!);
        return Expression.Property(holder, complex.ClrType.GetProperty(path[(dot + 1)..])!);
    }

    // a < b — a <= b when the end is held — lifted to the nullable type either side has.
    private static BinaryExpression Before(Expression a, Expression b, bool inclusive)
    {
        var type = Nullable(a.Type);
        return inclusive
            ? Expression.LessThanOrEqual(Lift(a, type), Lift(b, type), liftToNull: false, method: null)
            : Expression.LessThan(Lift(a, type), Lift(b, type), liftToNull: false, method: null);
    }

    private static Expression Lift(Expression e, Type type) => e.Type == type ? e : Expression.Convert(e, type);

    private static Type Nullable(Type type) =>
        type.IsValueType && System.Nullable.GetUnderlyingType(type) is null ? typeof(Nullable<>).MakeGenericType(type) : type;

    private static async Task<object?> FirstOfAsync<[DynamicallyAccessedMembers(DataTrimming.Entity)] TEntity>(
        DbContext context, LambdaExpression where, CancellationToken cancellationToken)
        where TEntity : class =>
        await context.Set<TEntity>()
            .AsNoTracking()
            .IgnoreQueryFilters([ModelBuilderExtensions.TenantFilter])
            .FirstOrDefaultAsync((Expression<Func<TEntity, bool>>)where, cancellationToken)
            .ConfigureAwait(false);

    // The first row the reader may see: through every filter — the tenant in flight's above all, and the soft delete's.
    private static async Task<object?> ReadableOfAsync<[DynamicallyAccessedMembers(DataTrimming.Entity)] TEntity>(
        DbContext context, LambdaExpression where, CancellationToken cancellationToken)
        where TEntity : class =>
        await context.Set<TEntity>()
            .AsNoTracking()
            .FirstOrDefaultAsync((Expression<Func<TEntity, bool>>)where, cancellationToken)
            .ConfigureAwait(false);

    /// <summary>
    ///     What a row holds for a rule: its key, and its range — an end of null is open, and an end that is
    ///     <paramref name="Inclusive" /> one of the range's own (a <c>DateRange</c>'s last day).
    /// </summary>
    internal sealed record Span(object?[] Keys, IComparable From, IComparable? To, bool Inclusive = false)
    {
        internal bool Empty => To is not null && !Precedes(From, To);

        internal bool Overlaps(Span other) =>
            Keys.SequenceEqual(other.Keys) &&
            (To is null || Precedes(other.From, To)) &&
            (other.To is null || Precedes(From, other.To));

        private bool Precedes(IComparable a, IComparable b) => Inclusive ? a.CompareTo(b) <= 0 : a.CompareTo(b) < 0;
    }
}
