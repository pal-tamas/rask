using System.Runtime.CompilerServices;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Rask.Core.Authorization;

namespace Rask.Data;

/// <summary>
///     A write of a shared aggregate that holds a tenant's own values (<see cref="PerTenant{TAggregate}" />), refused the
///     aggregate's own rule — what its shared row asks, the role <c>admin</c> for an <c>ISharedBy</c> one unless its
///     <c>[Authorize]</c> says otherwise: it waits for its save. A save that changes nothing but the tenant's own values is the
///     tenant's write and goes through; one that changes anything else of the shared row is refused as it would have been
///     at once. A step with an <c>[Authorize]</c> of its own is asked that, and never waits.
/// </summary>
internal static class TenantOnlyWrites
{
    // The write in flight that waits for its save: an entry's, asked before its context exists, in its own flow…
    private static readonly AsyncLocal<Waiting?> InFlow = new();

    // …or a save's, asked on the context it is staged on.
    private static readonly ConditionalWeakTable<DbContext, Waiting> OnContext = [];

    /// <summary>
    ///     Lets a write refused <paramref name="rule" /> wait for its save, when <paramref name="aggregate" /> holds a tenant's
    ///     own values and <paramref name="rule" /> is the aggregate's own; false otherwise, and the write is refused at once.
    /// </summary>
    internal static bool Wait(Type aggregate, string write, IAuthorizeData[] rule, DbContext? context)
    {
        if (TenantValues.Of(aggregate).Count == 0 ||
            !OperationRules.TryGet(aggregate, WriteAuthorization.Save, out var shared) || !Same(rule, shared))
        {
            return false;
        }

        var waiting = new Waiting(aggregate, write, rule);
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

    /// <summary>Whether <paramref name="write" /> of <paramref name="aggregate" /> in flight waits for its save.</summary>
    internal static bool Waits(Type aggregate, string write) =>
        InFlow.Value is { Settled: false } waiting && waiting.Aggregate == aggregate &&
        string.Equals(waiting.Write, write, StringComparison.Ordinal);

    /// <summary>
    ///     Settles the write waiting for this save: refused when the save changes more of the aggregate than its tenant's own
    ///     values.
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
        if (!entries.Exists(e => waiting.Aggregate.IsInstanceOfType(e.Entity)))
        {
            return;
        }

        waiting.Settled = true;
        OnContext.Remove(context);

        if (entries.Exists(e => ChangesTheSharedRow(e, waiting.Aggregate)))
        {
            throw WriteAuthorization.Forbidden(waiting.Aggregate, waiting.Write, waiting.Rule);
        }
    }

    // The same rule: generated code shares one array for every write that names none of its own, and a rule written twice
    // alike is alike.
    private static bool Same(IAuthorizeData[] rule, IAuthorizeData[] other) =>
        ReferenceEquals(rule, other) ||
        (rule.Length == other.Length && rule.Zip(other).All(static p =>
            p.First.GetType() == p.Second.GetType() &&
            string.Equals(p.First.Roles, p.Second.Roles, StringComparison.Ordinal) &&
            string.Equals(p.First.Policy, p.Second.Policy, StringComparison.Ordinal) &&
            string.Equals(p.First.AuthenticationSchemes, p.Second.AuthenticationSchemes, StringComparison.Ordinal)));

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

    private sealed class Waiting(Type aggregate, string write, IAuthorizeData[] rule)
    {
        public Type Aggregate { get; } = aggregate;

        public string Write { get; } = write;

        public IAuthorizeData[] Rule { get; } = rule;

        public bool Settled { get; set; }
    }
}
