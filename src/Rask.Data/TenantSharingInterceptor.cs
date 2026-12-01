using System.Data.Common;
using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Rask.Data;

/// <summary>
///     Records, in the save's own transaction, that a tenant uses each <see cref="ISharedBy{TTenant}" /> row a row of the
///     tenant's names — and each one created while the tenant is in flight — so the tenant reads it from then on.
/// </summary>
/// <remarks>
///     <para>
///         The rows are collected before the save, from what it sets: an added row's references, a changed row's only
///         when they changed. They are written after the save's own commands and before its commit, as one "insert
///         unless there" per sharing table (<see cref="TenantSharingWrite" />), so a save that rolls back takes them with
///         it and two saves recording the same use both commit.
///     </para>
///     <para>
///         A save with no transaction of its own around it is made to begin one
///         (<see cref="AutoTransactionBehavior.Always" />), and the uses are written as EF Core commits it — inside the
///         execution strategy, so a retried save writes them again. A save inside a transaction already open — a
///         <c>Db.Transaction</c>, the caller's own — writes them once the save's commands are done.
///     </para>
/// </remarks>
internal sealed class TenantSharingInterceptor : SaveChangesInterceptor, IDbTransactionInterceptor
{
    internal static readonly TenantSharingInterceptor Instance = new();

    private static readonly ConditionalWeakTable<DbContext, Pending> InFlight = [];

    private TenantSharingInterceptor()
    {
    }

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Collect(eventData.Context);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Collect(eventData.Context);
        return new(result);
    }

    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        WriteLeftAsync(eventData.Context, CancellationToken.None).GetAwaiter().GetResult();
        return result;
    }

    public override async ValueTask<int> SavedChangesAsync(
        SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        await WriteLeftAsync(eventData.Context, cancellationToken).ConfigureAwait(false);
        return result;
    }

    public override void SaveChangesFailed(DbContextErrorEventData eventData) => Forget(eventData.Context);

    public override Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        Forget(eventData.Context);
        return Task.CompletedTask;
    }

    public override void SaveChangesCanceled(DbContextEventData eventData) => Forget(eventData.Context);

    public override Task SaveChangesCanceledAsync(DbContextEventData eventData, CancellationToken cancellationToken = default)
    {
        Forget(eventData.Context);
        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    InterceptionResult IDbTransactionInterceptor.TransactionCommitting(
        DbTransaction transaction, TransactionEventData eventData, InterceptionResult result)
    {
        WriteAsync(eventData.Context, transaction, CancellationToken.None).GetAwaiter().GetResult();
        return result;
    }

    /// <inheritdoc/>
    async ValueTask<InterceptionResult> IDbTransactionInterceptor.TransactionCommittingAsync(
        DbTransaction transaction, TransactionEventData eventData, InterceptionResult result, CancellationToken cancellationToken)
    {
        await WriteAsync(eventData.Context, transaction, cancellationToken).ConfigureAwait(false);
        return result;
    }

    // What the save will record; and, with no transaction around it, a transaction of its own made to begin.
    private static void Collect(DbContext? context)
    {
        if (context is null || !ConventionRegistry.AnyShared)
        {
            return;
        }

        InFlight.Remove(context);
        var uses = new List<TenantUse>();

        foreach (var entry in context.ChangeTracker.Entries())
        {
            if (entry.State is EntityState.Added or EntityState.Modified)
            {
                Collect(entry, uses);
            }
        }

        if (uses.Count == 0)
        {
            return;
        }

        var pending = new Pending(uses, context.Database.AutoTransactionBehavior);
        if (context.Database.CurrentTransaction is null)
        {
            context.Database.AutoTransactionBehavior = AutoTransactionBehavior.Always;
        }

        InFlight.AddOrUpdate(context, pending);
    }

    private static void Collect(EntityEntry entry, List<TenantUse> uses)
    {
        var type = entry.Metadata.ClrType;

        // A shared row made while a tenant is in flight is that tenant's to read at once.
        if (entry.State == EntityState.Added && ConventionRegistry.IsShared(type) && TenantSharing.InFlight() is { } maker &&
            entry.Metadata.FindPrimaryKey()?.Properties is [var key] && entry.Property(key.Name).CurrentValue is { } id)
        {
            uses.Add(new TenantUse(type, maker, id));
        }

        if (!ConventionRegistry.IsPerTenant(type))
        {
            return;
        }

        foreach (var reference in entry.Metadata.GetForeignKeys())
        {
            if (reference.Properties.Count != 1 || !ConventionRegistry.IsShared(reference.PrincipalEntityType.ClrType) ||
                ReferencedTenantCheck.SetBy(entry, reference) is not [{ } named] ||
                TenantOf(entry) is not { } tenant)
            {
                continue;
            }

            uses.Add(new TenantUse(reference.PrincipalEntityType.ClrType, tenant, named));
        }
    }

    // The row's own TenantId when it keeps one — a row saved inside Tenant.Across() says its tenant there — else the
    // tenant in flight; null when neither names one.
    private static Guid? TenantOf(EntityEntry entry) =>
        entry.Metadata.FindProperty(Columns.TenantId) is { } column &&
        TenantColumn.Carried(entry.Property(column.Name).CurrentValue) is { } own
            ? own
            : TenantSharing.InFlight();

    // EF Core's own transaction, committing: the uses go in before it does.
    private static async Task WriteAsync(DbContext? context, DbTransaction transaction, CancellationToken cancellationToken)
    {
        if (context is null || !InFlight.TryGetValue(context, out var pending))
        {
            return;
        }

        InFlight.Remove(context);
        context.Database.AutoTransactionBehavior = pending.Behavior;
        await TenantSharingWrite.RunAsync(context, transaction, pending.Uses, cancellationToken).ConfigureAwait(false);
    }

    // A save inside a transaction already open, which commits later: the uses go in now, inside it.
    private static async Task WriteLeftAsync(DbContext? context, CancellationToken cancellationToken)
    {
        if (context is null || !InFlight.TryGetValue(context, out var pending))
        {
            return;
        }

        InFlight.Remove(context);
        context.Database.AutoTransactionBehavior = pending.Behavior;

        if (context.Database.CurrentTransaction?.GetDbTransaction() is not { } transaction)
        {
            throw new InvalidOperationException(
                "A save that names a shared row committed without the transaction its sharing is written in. Rask makes " +
                "such a save begin one; a context whose AutoTransactionBehavior is set by hand during the save cannot " +
                "record the tenant's use.");
        }

        await TenantSharingWrite.RunAsync(context, transaction, pending.Uses, cancellationToken).ConfigureAwait(false);
    }

    private static void Forget(DbContext? context)
    {
        if (context is not null && InFlight.TryGetValue(context, out var pending))
        {
            InFlight.Remove(context);
            context.Database.AutoTransactionBehavior = pending.Behavior;
        }
    }

    private sealed record Pending(List<TenantUse> Uses, AutoTransactionBehavior Behavior);
}
