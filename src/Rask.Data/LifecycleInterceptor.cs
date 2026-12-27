using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Rask.Data;

/// <summary>
///     Raises each aggregate's generated lifecycle event in every save that writes it — <c>XCreated</c> for an insert,
///     <c>XUpdated</c> for a real change (its children's included), <c>XDeleted</c> for a delete — onto the aggregate,
///     after the save's rules passed and before the outbox and the publish read its events; and only when something
///     hears it (<see cref="LifecycleEvents.Wanted" />), so a save nobody listens to raises nothing.
/// </summary>
/// <remarks>
///     <para>
///         A save that fails keeps its events on the aggregate, as every domain event is kept, and a rollback puts them
///         back; so the lifecycle event is first taken back off and made again from what the save now writes — a retry
///         raises it once, from the change it really makes.
///     </para>
///     <para>
///         An aggregate whose key the store makes has none yet: its <c>XCreated</c> is made again once the row is
///         written, in the save's own transaction, before the outbox's row and the publish carry it on
///         (<see cref="LifecycleEvents.Keyed" />).
///     </para>
/// </remarks>
internal sealed class LifecycleInterceptor : SaveChangesInterceptor
{
    internal static readonly LifecycleInterceptor Instance = new();

    private LifecycleInterceptor()
    {
    }

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        // A synchronous save has no other way to open the transaction a late key needs.
        RaiseAsync(eventData.Context, CancellationToken.None).GetAwaiter().GetResult();
        return result;
    }

    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        await RaiseAsync(eventData.Context, cancellationToken).ConfigureAwait(false);
        return result;
    }

    private static async Task RaiseAsync(DbContext? context, CancellationToken cancellationToken)
    {
        if (context is null || !LifecycleEvents.AnyWanted)
        {
            return;
        }

        var touched = Touched(context);
        if (touched is null)
        {
            return;
        }

        List<IEvent>? late = null;
        foreach (var (root, children) in touched.Values)
        {
            if (Raise(root, children) is { } beforeKey)
            {
                (late ??= []).Add(beforeKey);
            }
        }

        if (late is not null)
        {
            // The row's key is the store's: make the event again once it is written, before the transaction commits.
            await SaveTransaction.Open(context, cancellationToken).ConfigureAwait(false);
            SaveFollowUps.Add(context, _ =>
            {
                foreach (var e in late)
                {
                    LifecycleEvents.Key(e);
                }

                return Task.CompletedTask;
            });
        }
    }

    // Each aggregate the save writes, with the child collections it changes, in the order the tracker lists them.
    private static Dictionary<object, (EntityEntry Root, HashSet<string> Children)>? Touched(DbContext context)
    {
        // Each child is walked up to its root: by the index, or a save of N children searches the tracked rows N times.
        using var principals = TrackedPrincipals.During(context);
        Dictionary<object, (EntityEntry Root, HashSet<string> Children)>? touched = null;
        foreach (var entry in context.ChangeTracker.Entries())
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted))
            {
                continue;
            }

            var root = entry.Entity is IAggregate ? entry : RootOf(context, entry);
            var member = root is null || ReferenceEquals(root, entry) ? null : MemberDiff.NavigationTo(root.Metadata, entry.Metadata.ClrType);
            if (root is null || LifecycleEvents.Of(root.Metadata.ClrType) is null)
            {
                continue;
            }

            touched ??= new(ReferenceEqualityComparer.Instance);
            if (!touched.TryGetValue(root.Entity, out var seen))
            {
                touched[root.Entity] = seen = (root, new HashSet<string>(StringComparer.Ordinal));
            }

            if (member is not null)
            {
                seen.Children.Add(member);
            }
        }

        return touched;
    }

    // Up its foreign key; a row a save let go is a detached copy whose parent key nobody kept, so its root says — as the
    // rules' own walk finds it (DomainValidation).
    private static EntityEntry? RootOf(DbContext context, EntityEntry entry)
    {
        if (entry.Entity is not IEntity)
        {
            return null;
        }

        return AuditingInterceptor.RootOf(context, entry) ?? (ChildWrites.RootThatLetGo(entry.Entity) is { } root ? context.Entry(root) : null);
    }

    // Raises the root's lifecycle event when it is heard; returns it when its key is still the store's to give.
    private static IEvent? Raise(EntityEntry root, HashSet<string> children)
    {
        var lifecycle = LifecycleEvents.Of(root.Metadata.ClrType)!;
        if (root.Entity is not IProjectionCarrier carrier)
        {
            return null;
        }

        carrier.Withdraw(lifecycle.Owns);
        switch (root.State)
        {
            case EntityState.Added when LifecycleEvents.Wanted(lifecycle.Created):
                var created = lifecycle.Create!(root.Entity);
                carrier.Raise(created);
                if (root.Metadata.FindPrimaryKey()?.Properties is [var key] && root.Property(key.Name).IsTemporary)
                {
                    LifecycleEvents.MadeBeforeKey(created, root.Entity, lifecycle.Create);
                    return created;
                }

                return null;
            case EntityState.Deleted when LifecycleEvents.Wanted(lifecycle.Deleted):
                carrier.Raise(lifecycle.Delete!(root.Entity, ReadSnapshot.Of(root)));
                return null;
            case EntityState.Modified or EntityState.Unchanged when LifecycleEvents.Wanted(lifecycle.Updated):
                var (members, before) = ChangedMembers.Of(root, children);
                if (members.Count > 0)
                {
                    carrier.Raise(lifecycle.Update!(root.Entity, members, before));
                }

                return null;
            default:
                return null;
        }
    }
}
