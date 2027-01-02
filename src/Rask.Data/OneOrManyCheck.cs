using System.Collections;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata;
using Rask.Wire;

namespace Rask.Data;

/// <summary>
///     Before a save: every list that holds one at least (<see cref="IOneOrMany" />) of each aggregate it keeps still does, or the
///     save is refused as a required field left empty is, under the list.
/// </summary>
/// <remarks>
///     <para>
///         A list is looked at as it stands in memory. Only one that is empty there because nobody read it — an entity a context of the
///         app's own tracks without <c>Include</c> — is asked of the database: one query a list and save, for all its owners at once,
///         and what the save itself deletes is taken off the answer.
///     </para>
///     <para>
///         A stored row that has none already is archived and restored as it is: neither changes the list, and an app may have such rows
///         from before the list was said to hold one.
///     </para>
/// </remarks>
internal static class OneOrManyCheck
{
    // The same ceiling AggregateChildren walks down with.
    private const int Deepest = 4;

    private static readonly MethodInfo StoredMethod =
        ((MethodCallExpression)((Expression<Func<Task<Dictionary<object, int>>>>)(() => StoredAsync<object, object>(null!, null!, null!, default))).Body)
        .Method.GetGenericMethodDefinition();

    // The lists of an entity type that hold one at least, and whether it reaches any: a save of a type that has none walks nothing.
    private static readonly ConditionalWeakTable<IEntityType, INavigation[]> Lists = [];
    private static readonly ConditionalWeakTable<IEntityType, StrongBox<bool>> Reaching = [];

    /// <summary>A failure under each list the save would leave empty; none when it leaves none so.</summary>
    /// <param name="context">The context being saved.</param>
    /// <param name="roots">The aggregates the save touches.</param>
    /// <param name="cancellationToken">Cancels the queries.</param>
    internal static async Task<List<FieldFailure>> FailuresAsync(
        DbContext context, IReadOnlyCollection<EntityEntry> roots, CancellationToken cancellationToken)
    {
        var empty = new List<EmptyList>();
        foreach (var root in roots.Where(static r => r.State != EntityState.Deleted && Reaches(r.Metadata)))
        {
            Walk(context, root, root, SavedRows.PlaceOf(context, root.Entity), 0, empty);
        }

        if (empty.Count == 0)
        {
            return [];
        }

        var unread = empty.Where(static list => list.Unread).ToList();
        foreach (var lists in unread.GroupBy(static list => list.List))
        {
            await AskAsync(context, lists.Key, [.. lists], cancellationToken).ConfigureAwait(false);
        }

        return [.. empty.Where(static list => list.Kept <= 0).Select(static list => new FieldFailure(Rules.Required, [list.Path]))];
    }

    /// <summary>Says the lists of <paramref name="entity" />, a row of an aggregate loaded whole, were read.</summary>
    internal static void MarkLoaded(DbContext context, IEntityType type, object entity)
    {
        foreach (var list in ListsOf(type))
        {
            context.Entry(entity).Collection(list.Name).IsLoaded = true;
        }
    }

    // Every list left empty of what `holder` holds, at any depth, named as the aggregate's form names it.
    private static void Walk(DbContext context, EntityEntry root, EntityEntry holder, string path, int depth, List<EmptyList> empty)
    {
        if (depth >= Deepest)
        {
            return;
        }

        foreach (var navigation in holder.Metadata.GetNavigations().Where(IsList))
        {
            var held = ((IEnumerable?)navigation.GetGetter().GetClrValue(holder.Entity))?.Cast<object>().ToList() ?? [];
            if (held.Count == 0)
            {
                if (HoldsOne(navigation) && Emptied(context, root, holder, navigation, path) is { } list)
                {
                    empty.Add(list);
                }
            }
            else if (Reaches(navigation.TargetEntityType))
            {
                for (var place = 0; place < held.Count; place++)
                {
                    var row = string.Create(CultureInfo.InvariantCulture, $"{path}{navigation.Name}[{place}].");
                    Walk(context, root, context.Entry(held[place]), row, depth + 1, empty);
                }
            }
        }
    }

    private static bool IsList(INavigation navigation) => navigation.IsCollection && AggregateChildren.IsChild(navigation.TargetEntityType.ClrType);

    private static bool HoldsOne(INavigation navigation) => typeof(IOneOrMany).IsAssignableFrom(navigation.PropertyInfo?.PropertyType);

    private static INavigation[] ListsOf(IEntityType type) =>
        Lists.GetValue(type, static t => [.. t.GetNavigations().Where(static n => IsList(n) && HoldsOne(n))]);

    // Whether the type holds such a list, or a row of it does.
    private static bool Reaches(IEntityType type) => Reaching.GetValue(type, static t => new(Reaches(t, 0))).Value;

    private static bool Reaches(IEntityType type, int depth) =>
        depth < Deepest &&
        (ListsOf(type).Length > 0 || type.GetNavigations().Where(IsList).Any(list => Reaches(list.TargetEntityType, depth + 1)));

    // The list as the save leaves it, or null for one the save may leave so.
    private static EmptyList? Emptied(DbContext context, EntityEntry root, EntityEntry holder, INavigation navigation, string path)
    {
        var values = navigation.ForeignKey.PrincipalKey.Properties.Select(key => holder.Property(key.Name).CurrentValue).ToArray();
        var deleted = holder.State == EntityState.Added ? 0 : Deleted(context, navigation, values);
        if (deleted == 0 && IsArchiving(root))
        {
            return null;
        }

        var unread = holder.State != EntityState.Added && !holder.Collection(navigation.Name).IsLoaded;
        return new EmptyList(holder, navigation, path + navigation.Name, values, unread) { Kept = -deleted };
    }

    // How many rows of the list the save deletes.
    private static int Deleted(DbContext context, INavigation navigation, object?[] values) =>
        context.ChangeTracker.Entries().Count(row =>
            row.State == EntityState.Deleted &&
            navigation.TargetEntityType.IsAssignableFrom(row.Metadata) &&
            navigation.ForeignKey.Properties.Select(key => row.Property(key.Name).OriginalValue).SequenceEqual(values));

    private static bool IsArchiving(EntityEntry root) =>
        root.State == EntityState.Modified &&
        root.Metadata.FindProperty(Columns.ArchivedAt) is not null &&
        root.Property(Columns.ArchivedAt) is { IsModified: true } archived &&
        !Equals(archived.OriginalValue, archived.CurrentValue);

    // Adds what the database holds to each list, the lists of one navigation.
    private static async Task AskAsync(DbContext context, INavigation navigation, List<EmptyList> lists, CancellationToken cancellationToken)
    {
        if (navigation.ForeignKey.Properties is [var key])
        {
            var stored = await Stored(context, navigation.TargetEntityType, key, [.. lists.Select(static list => list.Owner[0]!)], cancellationToken)
                .ConfigureAwait(false);
            lists.ForEach(list => list.Kept += stored.GetValueOrDefault(list.Owner[0]!));
            return;
        }

        // A key of several columns: rare enough to ask owner by owner.
        foreach (var list in lists)
        {
            await list.Holder.Collection(navigation.Name).Query().Cast<object>().ForEachAsync(_ => list.Kept++, cancellationToken).ConfigureAwait(false);
        }
    }

    [UnconditionalSuppressMessage("Trimming", "IL2060",
        Justification = "The type arguments are a mapped entity type and its key's type, which EF Core already roots.")]
    [UnconditionalSuppressMessage("AOT", "IL3050",
        Justification = "As above: a mapped entity type, always a reference type, and its key's own type.")]
    private static Task<Dictionary<object, int>> Stored(
        DbContext context, IEntityType rows, IProperty key, List<object> owners, CancellationToken cancellationToken) =>
        (Task<Dictionary<object, int>>)StoredMethod.MakeGenericMethod(rows.ClrType, key.ClrType)
            .Invoke(null, [context, key, owners, cancellationToken])!;

    // SELECT Owner, COUNT(*) FROM Rows WHERE Owner IN (…) GROUP BY Owner, through the rows' own filters.
    private static async Task<Dictionary<object, int>> StoredAsync<[DynamicallyAccessedMembers(DataTrimming.Entity)] TRow, TKey>(
        DbContext context, IProperty key, List<object> owners, CancellationToken cancellationToken)
        where TRow : class
    {
        List<TKey> asked = [.. owners.Cast<TKey>()];
        var row = Expression.Parameter(typeof(TRow), "row");
        var owner = Expression.Lambda<Func<TRow, TKey>>(StoredProperty.Of(row, key), row);
        var counted = await ISharedRow.SetOf<TRow>(context, key.DeclaringType.ContainingEntityType)
            .AsNoTracking()
            .Select(owner)
            .Where(held => asked.Contains(held))
            .GroupBy(static held => held)
            .Select(static held => new { held.Key, Count = held.Count() })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return counted.ToDictionary(static held => (object)held.Key!, static held => held.Count);
    }

    // One list empty in memory. Kept is what it holds once the save is done, as far as is known.
    private sealed record EmptyList(EntityEntry Holder, INavigation List, string Path, object?[] Owner, bool Unread)
    {
        public int Kept { get; set; }
    }
}
