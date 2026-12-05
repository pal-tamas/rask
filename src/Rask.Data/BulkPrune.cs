using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Rask.Data;

/// <summary>
///     What <c>b.Prune(x =&gt; …)</c> deletes on each run: the rows its predicate matches, for good, in batches — every tenant's,
///     and a soft-deleted aggregate's removed rather than stamped.
/// </summary>
/// <remarks>
///     <para>
///         A prune is housekeeping, not a tenant's work: it runs inside <c>Tenant.Across()</c>, so one declaration
///         clears the expired rows of every tenant. The soft-delete filter is lifted too — a prune of an
///         <see cref="ISoftDeletes" /> aggregate deletes the rows, and its predicate sees the stamped ones beside the live
///         ones, so <c>x =&gt; x.DeletedAt &lt; cutoff</c> clears only what was retired long enough ago.
///     </para>
///     <para>
///         Each batch is one <c>DELETE</c> statement in a <c>Db.Transaction</c> of its own, so a prune of a million rows
///         never holds one transaction open over all of them; the pages showing them hear of each batch after its commit.
///     </para>
/// </remarks>
internal static class BulkPrune
{
    /// <summary>The annotation Rask.Jobs' <c>b.Prune(…)</c> declares a prune with, while the model is being built.</summary>
    internal const string DeclaredAnnotation = "Rask:Prune:Declared";

    /// <summary>The runtime annotation the built model carries a prune on (<see cref="PruneConvention" />).</summary>
    internal const string Annotation = "Rask:Prune";

    /// <summary>Deletes at most <paramref name="batchSize" /> rows <paramref name="which" /> matches, oldest key first.</summary>
    /// <returns>How many rows were deleted.</returns>
    internal static Task<int> Batch<[DynamicallyAccessedMembers(DataTrimming.Entity)] T>(
        Expression<Func<T, bool>> which, int batchSize, CancellationToken cancellationToken)
        where T : class, IAggregate
    {
        ArgumentNullException.ThrowIfNull(which);
        return Batch<T>((_, _) => Task.FromResult(which), batchSize, cancellationToken);
    }

    /// <summary>
    ///     Deletes at most <paramref name="batchSize" /> rows the predicate <paramref name="which" /> works out over the
    ///     batch's own context matches, oldest key first — for a predicate that reads another table through that context,
    ///     in the batch's transaction and across every tenant.
    /// </summary>
    /// <returns>How many rows were deleted.</returns>
    internal static async Task<int> Batch<[DynamicallyAccessedMembers(DataTrimming.Entity)] T>(
        Func<DbContext, CancellationToken, Task<Expression<Func<T, bool>>>> which, int batchSize, CancellationToken cancellationToken)
        where T : class, IAggregate
    {
        ArgumentNullException.ThrowIfNull(which);
        ArgumentOutOfRangeException.ThrowIfLessThan(batchSize, 1);

        using var everyTenant = TenantInFlight.Across();
        return await Db.Transaction(async () =>
        {
            var context = Db.CreateContext();
            await using var contextScope = context.ConfigureAwait(false);
            var rows = await which(context, cancellationToken).ConfigureAwait(false);
            var written = await Rows(context, rows, batchSize).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
            BulkSetWrite.Written(context, context.Model.FindEntityType(typeof(T))!, written);
            return written;
        }, cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    ///     The rows one batch deletes: the first <paramref name="batchSize" /> <paramref name="which" /> matches by key, the
    ///     soft-deleted ones among them. A fresh query each batch, so what the predicate reads of the clock is read again then.
    /// </summary>
    internal static IQueryable<T> Rows<[DynamicallyAccessedMembers(DataTrimming.Entity)] T>(
        DbContext context, Expression<Func<T, bool>> which, int batchSize)
        where T : class
    {
        var key = context.Model.FindEntityType(typeof(T))!.FindPrimaryKey()!.Properties[0].Name;
        return context.Set<T>()
            .IgnoreQueryFilters([ModelBuilderExtensions.SoftDeleteFilter])
            .Where(which)
            .OrderBy(e => EF.Property<object>(e, key))
            .Take(batchSize);
    }

    /// <summary>
    ///     Why a <c>DELETE</c> statement cannot prune <paramref name="type" />, or <see langword="null" /> when it can: a rule
    ///     Rask asks of each row in C# — its <c>DeletionRules()</c>, a handler of its <c>XDeleted</c>, a <c>LockedBy</c>
    ///     on it or on a child a cascade deletes — which one statement would skip.
    /// </summary>
    internal static string? WhyNot(IEntityType type)
    {
        foreach (var held in BulkSetWrite.Held(type, 0))
        {
            var named = held == type ? type.ClrType.Name : $"{type.ClrType.Name}'s {held.ClrType.Name}";
            if (GeneratedDomainRules.Of(held.ClrType)?.ValidateDelete is not null)
            {
                return $"{named} overrides DeletionRules()";
            }

            if (DeclaredDependents.Of(held.ClrType) is [var dependents, ..])
            {
                return $"{named} holds its {dependents.Dependent.Name} rows as dependents ({dependents.Property})";
            }

            if (LifecycleEvents.Of(held.ClrType)?.Deleted is { } deleted && Cqrs.CqrsRegistry.IsHandled(deleted))
            {
                return $"{named}'s delete is heard (On({deleted.Name}))";
            }

            if (!ParentLocks.Of(held.ClrType).IsEmpty)
            {
                return $"{named} declares LockedBy";
            }
        }

        return null;
    }

    /// <summary>The entity types of <paramref name="model" /> that declare a prune.</summary>
    internal static List<IEntityType> Declaring(IModel model) => [.. model.GetEntityTypes().Where(static e => Of(e) is not null)];

    /// <summary>
    ///     The prune <paramref name="type" /> declares, or <see langword="null" />: the runtime annotation, or — in a model
    ///     built without Rask's conventions — the declaration itself.
    /// </summary>
    internal static object? Of(IEntityType type) =>
        type.FindRuntimeAnnotationValue(Annotation) ?? type.FindAnnotation(DeclaredAnnotation)?.Value;
}
