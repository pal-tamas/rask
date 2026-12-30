using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Rask.Data;

/// <summary>
///     Clears every reference declared <c>b.Reference(f =&gt; f.Vehicle).ClearsOnDelete()</c> that names a row the save
///     deletes: each referencing aggregate is loaded whole and its key set to null in the same save, so its rules are asked,
///     its <c>Version</c> and stamps move, and it raises its <c>XUpdated</c> — as an update of its own would.
/// </summary>
/// <remarks>
///     <para>
///         Not a <c>SET NULL</c> in the database: a statement that clears the rows behind the save's back asks no rule,
///         raises no event and bumps no version. The key stays <c>NoAction</c>, so a row the save did not clear — one written
///         since the rows were read, or one of another tenant, which this tenant's save never reads — still refuses the
///         delete, with the reference's sentence.
///     </para>
///     <para>
///         A list of references (<see cref="BelongsToMany{TTarget}" />) lets the one that names the row go instead, and one that holds
///         one at least (<see cref="BelongsToOneOrMany{TTarget}" />) refuses the delete of its last.
///     </para>
///     <para>
///         Run first in the save, before its rules. An archived referencing row is cleared too: it still holds the key.
///     </para>
///     <para>
///         The aggregates a delete clears are the delete's own consequence, declared by the model: they are not counted
///         as further aggregates of the save (<see cref="OneAggregatePerTransactionInterceptor" />).
///     </para>
/// </remarks>
internal static class ReferenceClearing
{
    /// <summary>The foreign-key annotation <c>ClearsOnDelete()</c> writes.</summary>
    internal const string Annotation = "Rask:ClearsOnDelete";

    // An aggregate nests no deeper than this (AggregateChildren stops at the same depth).
    private const int MaxDepth = 4;

    // Captured from a real expression, then opened to its definition, so the trimmer can follow it.
    private static readonly MethodInfo RowsMethod =
        ((MethodCallExpression)((Expression<Func<DbContext, Task<List<object>>>>)(c => RowsOfAsync<object>(c, null!, null!, default))).Body)
        .Method.GetGenericMethodDefinition();

    private static readonly MethodInfo ContainsMethod =
        ((MethodCallExpression)((Expression<Func<IEnumerable<object>, object, bool>>)((values, value) => values.Contains(value))).Body)
        .Method.GetGenericMethodDefinition();

    // Each context's rows its last save cleared, and their aggregates' roots.
    private static readonly ConditionalWeakTable<DbContext, HashSet<object>> ClearedBy = [];

    // What a delete staged on a context let go before its save (LetGoTracked), for that save to count as cleared.
    private static readonly ConditionalWeakTable<DbContext, HashSet<object>> LetGoAhead = [];

    /// <summary>Whether <paramref name="key" /> is a reference declared <c>ClearsOnDelete()</c>.</summary>
    internal static bool Clears(IReadOnlyForeignKey key) => key.FindAnnotation(Annotation)?.Value is true;

    /// <summary>Whether <paramref name="entity" /> is a row — or the root of one — the save of <paramref name="context" /> cleared.</summary>
    internal static bool Cleared(DbContext? context, object entity) =>
        context is not null && ClearedBy.TryGetValue(context, out var cleared) && cleared.Contains(entity);

    /// <summary>Clears, in the save <paramref name="context" /> is about to run, every reference that clears to a row it deletes.</summary>
    /// <param name="context">The context being saved.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    internal static async Task ClearAsync(DbContext context, CancellationToken cancellationToken)
    {
        ClearedBy.Remove(context);
        var cleared = new HashSet<object>(ReferenceEqualityComparer.Instance);
        if (LetGoAhead.TryGetValue(context, out var ahead))
        {
            LetGoAhead.Remove(context);
            cleared.UnionWith(ahead);
            ClearedBy.AddOrUpdate(context, cleared);
        }

        List<(IForeignKey Key, List<object> Values)>? work = null;
        foreach (var group in context.ChangeTracker.Entries()
                     .Where(static e => e.State == EntityState.Deleted)
                     .GroupBy(static e => e.Metadata))
        {
            foreach (var key in group.Key.GetReferencingForeignKeys().Where(static k => Clears(k) && k.Properties.Count == 1))
            {
                var principal = key.PrincipalKey.Properties[0].Name;
                var values = group.Select(e => e.Property(principal).OriginalValue).OfType<object>().ToList();
                if (values.Count > 0)
                {
                    (work ??= []).Add((key, values));
                }
            }
        }

        if (work is null)
        {
            return;
        }

        foreach (var (key, values) in work)
        {
            var column = key.Properties[0];
            foreach (var row in await RowsAsync(context, key.DeclaringEntityType, column, values, cancellationToken).ConfigureAwait(false))
            {
                await ClearRowAsync(context, context.Entry(row), key, cleared, cancellationToken).ConfigureAwait(false);
            }
        }

        if (cleared.Count > 0)
        {
            ClearedBy.AddOrUpdate(context, cleared);
        }
    }

    // One row's reference cleared — a link taken out of its list — in its aggregate, loaded whole.
    private static async Task ClearRowAsync(
        DbContext context, EntityEntry row, IForeignKey key, HashSet<object> cleared, CancellationToken cancellationToken)
    {
        if (row.State == EntityState.Deleted)
        {
            return;
        }

        var root = await RootAsync(context, row, 0, cancellationToken).ConfigureAwait(false);
        if (root is not null)
        {
            await AggregateChildren.LoadChildrenAsync(context, root.Entity, cancellationToken: cancellationToken).ConfigureAwait(false);
        }

        if (row.Entity is not ISharedRow)
        {
            row.Property(key.Properties[0].Name).CurrentValue = null;
        }
        else
        {
            LetGo(row, root!, key);
        }

        cleared.Add(row.Entity);
        if (root is not null)
        {
            cleared.Add(root.Entity);
        }
    }

    /// <summary>
    ///     Takes every link the context tracks to <paramref name="deleted" /> out of its list, where the list clears: EF Core, which
    ///     knows only that the reference is required, refuses the delete of a row a tracked one names before the save can clear it.
    /// </summary>
    /// <param name="context">The context the delete is staged on.</param>
    /// <param name="deleted">The rows to be deleted.</param>
    /// <exception cref="InUse">It is the last of a list that holds one at least.</exception>
    internal static void LetGoTracked(DbContext context, IEnumerable<EntityEntry> deleted)
    {
        foreach (var (row, key) in deleted.SelectMany(static row => row.Metadata.GetReferencingForeignKeys()
                     .Where(static key => Clears(key) && typeof(ISharedRow).IsAssignableFrom(key.DeclaringEntityType.ClrType))
                     .Select(key => (row, key))).ToList())
        {
            var id = row.Property(key.PrincipalKey.Properties[0].Name).CurrentValue;
            foreach (var link in context.ChangeTracker.Entries()
                         .Where(e => e.Metadata == key.DeclaringEntityType && e.State != EntityState.Deleted && Equals(e.Property(BelongsToLinks.Target).CurrentValue, id))
                         .ToList())
            {
                var held = link.Metadata.GetForeignKeys().Single(static k => k.PrincipalToDependent is not null);
                if (TrackedPrincipals.Find(context, held, [link.Property(BelongsToLinks.Owner).CurrentValue]) is not { } holder)
                {
                    continue;
                }

                // Whether it is the last is said by the whole list, not by what of it the context happens to hold.
                var list = holder.Collection(held.PrincipalToDependent!.Name);
                if (!list.IsLoaded)
                {
                    list.Load();
                }

                LetGo(link, holder, key);
                var ahead = LetGoAhead.GetValue(context, static _ => new HashSet<object>(ReferenceEqualityComparer.Instance));
                ahead.Add(link.Entity);
                ahead.Add(holder.Entity);
            }
        }
    }

    // Takes a link (BelongsToMany) out of the list that holds it, so the save deletes its row. The last one of a list that holds one at
    // least refuses the delete, as a reference that does not clear.
    private static void LetGo(EntityEntry link, EntityEntry holder, IForeignKey key)
    {
        var list = link.Metadata.GetForeignKeys().Select(static k => k.PrincipalToDependent).OfType<INavigation>().Single();
        var held = (IEnumerable<object>)list.GetGetter().GetClrValue(holder.Entity)!;
        if (held is IOneOrMany && held.Take(2).Count() < 2)
        {
            throw new InUse([ReferencedDelete.About(ReferencedDelete.SentenceFor(key), key.GetConstraintName())]);
        }

        list.GetCollectionAccessor()!.Remove(holder.Entity, link.Entity);
        link.State = EntityState.Deleted;
    }

    // The aggregate the row is part of — itself, or up its parents' keys — tracked, so its rules and its event see the change.
    private static async Task<EntityEntry?> RootAsync(DbContext context, EntityEntry entry, int depth, CancellationToken cancellationToken)
    {
        if (entry.Entity is IAggregate)
        {
            return entry;
        }

        if (depth >= MaxDepth ||
            entry.Metadata.GetForeignKeys().FirstOrDefault(ModelBuilderExtensions.IsChildKey) is not { Properties: [var held] } parent ||
            parent.PrincipalKey.Properties is not [var parentKey] ||
            entry.Property(held.Name).CurrentValue is not { } value)
        {
            return null;
        }

        var found = await RowsAsync(context, parent.PrincipalEntityType, parentKey, [value], cancellationToken).ConfigureAwait(false);
        return found is [var principal] ? await RootAsync(context, context.Entry(principal), depth + 1, cancellationToken).ConfigureAwait(false) : null;
    }

    // The tracked rows of `type` whose `property` is one of `values`: the tenant's own, soft-deleted ones included.
    [UnconditionalSuppressMessage("Trimming", "IL2060",
        Justification = "Enumerable.Contains and the query are closed over mapped property and entity types, which EF Core already roots.")]
    [UnconditionalSuppressMessage("AOT", "IL3050",
        Justification = "As above: the arrays and generic methods are of a mapped property's or entity's type.")]
    private static Task<List<object>> RowsAsync(
        DbContext context, IEntityType type, IProperty property, List<object> values, CancellationToken cancellationToken)
    {
        var array = Array.CreateInstance(property.ClrType, values.Count);
        for (var i = 0; i < values.Count; i++)
        {
            array.SetValue(values[i], i);
        }

        var row = Expression.Parameter(type.ClrType, "row");
        var among = Expression.Call(
            ContainsMethod.MakeGenericMethod(property.ClrType),
            QueryParameter.Of(array, array.GetType()),
            StoredProperty.Of(row, property));

        return (Task<List<object>>)RowsMethod.MakeGenericMethod(type.ClrType)
            .Invoke(null, [context, type, Expression.Lambda(among, row), cancellationToken])!;
    }

    private static async Task<List<object>> RowsOfAsync<[DynamicallyAccessedMembers(DataTrimming.Entity)] TEntity>(
        DbContext context, IEntityType type, LambdaExpression among, CancellationToken cancellationToken)
        where TEntity : class
    {
        var rows = await ISharedRow.SetOf<TEntity>(context, type)
            .Where((Expression<Func<TEntity, bool>>)among)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return [.. rows];
    }
}
