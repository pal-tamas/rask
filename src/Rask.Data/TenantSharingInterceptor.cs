using System.Data.Common;
using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;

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
        // The same work as the async path: a synchronous save has no other way to ask about a row a value names.
        CollectAsync(eventData, CancellationToken.None).GetAwaiter().GetResult();
        return result;
    }

    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        await CollectAsync(eventData, cancellationToken).ConfigureAwait(false);
        return result;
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

    // What the save will record — its uses, and the tenant values it writes — and, with no transaction around it, a
    // transaction of its own made to begin. A value refused refuses the save, and the interceptors after this are told.
    private static async Task CollectAsync(DbContextEventData eventData, CancellationToken cancellationToken)
    {
        if (eventData.Context is not { } context || !ConventionRegistry.AnyShared)
        {
            return;
        }

        InFlight.Remove(context);
        var uses = new List<TenantUse>();

        foreach (var entry in context.ChangeTracker.Entries().Where(static e => e.State is EntityState.Added or EntityState.Modified))
        {
            Collect(entry, uses);
        }

        List<TenantValueWrite> values;
        try
        {
            values = await TenantValueSave.CollectAsync(context, uses, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception refused)
        {
            await LaterSaveInterceptors.TellFailedAsync(Instance, LaterSaveInterceptors.Failed(eventData, refused), cancellationToken)
                .ConfigureAwait(false);
            throw;
        }

        if (uses.Count == 0 && values.Count == 0)
        {
            return;
        }

        var pending = new Pending(uses, values, context.Database.AutoTransactionBehavior);
        if (context.Database.CurrentTransaction is null)
        {
            context.Database.AutoTransactionBehavior = AutoTransactionBehavior.Always;

            // A save that changes nothing EF Core writes — only a tenant's own values — begins no transaction of EF Core's: it
            // gets one now, which its values are written and committed in, so what waits for a commit (a page's refresh) waits.
            if (values.Count > 0 && !WritesRows(context) && !context.Database.CreateExecutionStrategy().RetriesOnFailure)
            {
                pending.Own = await context.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
            }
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
        await WritePendingAsync(context, transaction.Connection!, transaction, pending, cancellationToken).ConfigureAwait(false);
    }

    // The uses, then the values on the sharing rows those uses made sure of.
    private static async Task WritePendingAsync(
        DbContext context, DbConnection connection, DbTransaction transaction, Pending pending, CancellationToken cancellationToken)
    {
        await TenantSharingWrite.RunAsync(
                context, connection, transaction, [.. pending.Uses, .. TenantSharingWrite.UsesOf(context, pending.Values)], cancellationToken)
            .ConfigureAwait(false);

        if (pending.Values.Count == 0)
        {
            return;
        }

        await TenantSharingWrite.SetValuesAsync(context, connection, transaction, pending.Values, cancellationToken).ConfigureAwait(false);
        foreach (var write in pending.Values)
        {
            TenantValues.Remember(write.Entity);
        }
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

        if (pending.Own is { } begun)
        {
            await using (begun.ConfigureAwait(false))
            {
                await WritePendingAsync(context, begun.GetDbTransaction().Connection!, begun.GetDbTransaction(), pending, cancellationToken)
                    .ConfigureAwait(false);
                await begun.CommitAsync(cancellationToken).ConfigureAwait(false);
            }

            return;
        }

        if (context.Database.CurrentTransaction?.GetDbTransaction() is { } transaction)
        {
            await WritePendingAsync(context, transaction.Connection!, transaction, pending, cancellationToken).ConfigureAwait(false);
            return;
        }

        // A save that changed nothing EF Core writes — only a tenant's own values — began no transaction: one of its own.
        if (pending.Values.Count == 0)
        {
            throw new InvalidOperationException(
                "A save that names a shared row committed without the transaction its sharing is written in. Rask makes " +
                "such a save begin one; a context whose AutoTransactionBehavior is set by hand during the save cannot " +
                "record the tenant's use.");
        }

        var own = await context.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await using (own.ConfigureAwait(false))
        {
            await WritePendingAsync(context, own.GetDbTransaction().Connection!, own.GetDbTransaction(), pending, cancellationToken)
                .ConfigureAwait(false);
            await own.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private static void Forget(DbContext? context)
    {
        if (context is not null && InFlight.TryGetValue(context, out var pending))
        {
            InFlight.Remove(context);
            context.Database.AutoTransactionBehavior = pending.Behavior;
            pending.Own?.Dispose();
        }
    }

    // Whether EF Core itself writes a row in this save.
    private static bool WritesRows(DbContext context) =>
        context.ChangeTracker.Entries().Any(static e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted);

#pragma warning disable CA1001 // the transaction is the save's: committed and disposed by WriteLeftAsync, or disposed by Forget
    private sealed record Pending(List<TenantUse> Uses, List<TenantValueWrite> Values, AutoTransactionBehavior Behavior)
#pragma warning restore CA1001
    {
        // The transaction a save of tenant values alone began for itself; disposing it uncommitted rolls it back.
        public IDbContextTransaction? Own { get; set; }
    }
}
