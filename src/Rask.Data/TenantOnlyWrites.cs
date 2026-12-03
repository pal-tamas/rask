using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace Rask.Data;

/// <summary>
///     A write of a shared aggregate that holds a tenant's own values (<see cref="BelongsToTenant{TAggregate}" />), refused the
///     roles its shared row asks: it waits for its save. A save that changes nothing but the tenant's own values is the
///     tenant's write — it asks the roles its operation names itself, if any (<c>b.Operation(nameof(Classify), roles: …)</c>),
///     and no shared row's; a save that changes anything else of the shared row is refused as it would have been at once.
/// </summary>
internal static class TenantOnlyWrites
{
    // Each write's own roles, by aggregate and write, as generated code told them.
    private static readonly ConcurrentDictionary<(Type Aggregate, string Write), string> Own = new();

    // The write in flight that waits for its save: an entry's, asked before its context exists, in its own flow…
    private static readonly AsyncLocal<Waiting?> InFlow = new();

    // …or a save's, asked on the context it is staged on.
    private static readonly ConditionalWeakTable<DbContext, Waiting> OnContext = [];

    /// <summary>Records the roles <paramref name="write" /> of <paramref name="aggregate" /> names itself.</summary>
    internal static void DeclareOwn(Type aggregate, string write, string roles) => Own[(aggregate, write)] = roles;

    /// <summary>
    ///     Lets a write refused <paramref name="roles" /> wait for its save, when <paramref name="aggregate" /> holds a tenant's
    ///     own values; false when it holds none, and the write is refused at once.
    /// </summary>
    internal static bool Wait(Type aggregate, string write, string roles, DbContext? context)
    {
        if (TenantValues.Of(aggregate).Count == 0)
        {
            return false;
        }

        var waiting = new Waiting(aggregate, write, roles);
        if (context is not null)
        {
            OnContext.AddOrUpdate(context, waiting);
        }
        else
        {
            InFlow.Value = waiting;
        }

        return true;
    }

    /// <summary>
    ///     Settles the write waiting for this save: refused when the save changes more of the aggregate than its tenant's own
    ///     values, or when those changed and the principal holds none of the roles its write names itself.
    /// </summary>
    /// <exception cref="Rask.Cqrs.ForbiddenException">The save is refused.</exception>
    internal static void Settle(DbContext context)
    {
        var waiting = OnContext.TryGetValue(context, out var staged) ? staged : InFlow.Value;
        if (waiting is null || waiting.Settled)
        {
            return;
        }

        var entries = context.ChangeTracker.Entries().ToList();
        var rows = entries.Where(e => waiting.Aggregate.IsInstanceOfType(e.Entity)).ToList();
        if (rows.Count == 0)
        {
            return;
        }

        waiting.Settled = true;
        OnContext.Remove(context);

        if (entries.Exists(e => ChangesTheSharedRow(e, waiting.Aggregate)))
        {
            throw WriteRoles.Forbidden(waiting.Aggregate, waiting.Write, waiting.Roles);
        }

        if (rows.Exists(static r => TenantValues.Changed(r).Count > 0) &&
            Own.TryGetValue((waiting.Aggregate, waiting.Write), out var own) &&
            !GeneratedOperations.Admits(own))
        {
            throw WriteRoles.Forbidden(waiting.Aggregate, waiting.Write, own);
        }
    }

    // Anything the save writes of the shared aggregate itself: the row added, deleted or changed in a value it stores, or
    // a child of it. A row of another aggregate is that aggregate's own write.
    private static bool ChangesTheSharedRow(EntityEntry entry, Type aggregate)
    {
        if (entry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted))
        {
            return false;
        }

        if (!aggregate.IsInstanceOfType(entry.Entity))
        {
            return entry.Entity is IEntity and not IAggregate;
        }

        return entry.State != EntityState.Modified || MemberDiff.Properties(entry).Any() || MemberDiff.Complex(entry).Any();
    }

    private sealed class Waiting(Type aggregate, string write, string roles)
    {
        public Type Aggregate { get; } = aggregate;

        public string Write { get; } = write;

        public string Roles { get; } = roles;

        public bool Settled { get; set; }
    }
}
