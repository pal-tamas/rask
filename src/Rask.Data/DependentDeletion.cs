using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore;
using Rask.Cqrs;
using Rask.Wire;

namespace Rask.Data;

/// <summary>
///     Deleting an aggregate that holds other aggregates as its dependents (<c>HasMany&lt;Transaction&gt;</c>, each
///     <c>Transaction</c> naming it by its <c>BelongsTo</c>): the parent's own rules first, then every dependent's — nothing is
///     deleted when any refuses — then the dependents, a batch to a transaction, and last the parent.
/// </summary>
/// <remarks>
///     <para>
///         The rules are asked in a read pass before anything is deleted, so a refusal deletes nothing and says which
///         dependent refused, in its own words. Each batch is then saved as one, its dependents' rules asked again in it — a
///         dependent changed between the two passes is refused there, and the batches before it stay deleted.
///     </para>
///     <para>
///         An interrupted delete leaves the parent and the dependents not yet deleted; deleting the parent again continues
///         where it stopped. Inside a <c>Db.Transaction</c> the batches join it, and the whole delete is that one transaction;
///         on a context of the caller's (<c>db:</c>) every dependent is staged on it, and the caller's save asks every rule.
///     </para>
/// </remarks>
internal static class DependentDeletion
{
    /// <summary>The most dependents one transaction deletes.</summary>
    internal const int BatchSize = 500;

    /// <summary>Whether <paramref name="parent" /> holds any dependents.</summary>
    internal static bool Has(Type parent) => DeclaredDependents.Of(parent).Length > 0;

    /// <summary>
    ///     Asks the parent's rules and its dependents', and deletes the dependents: what comes before the parent's own delete.
    /// </summary>
    /// <exception cref="RaskValidationException">The parent or a dependent refuses, or the parent moved past <paramref name="version" />.</exception>
    internal static async Task Clear<[DynamicallyAccessedMembers(DataTrimming.Entity)] TParent>(
        object key, int? version, CancellationToken cancellationToken)
        where TParent : class, IAggregate
    {
        var refused = await DryRun.OfDelete(() => GeneratedOperations.Found<TParent>(key, version, cancellationToken), cancellationToken)
            .ConfigureAwait(false);
        if (refused.Count == 0)
        {
            refused = await Refusals(typeof(TParent), key, demandRoles: true, cancellationToken).ConfigureAwait(false);
        }

        if (refused.Count > 0)
        {
            throw new RaskValidationException(refused);
        }

        await Delete(typeof(TParent), key, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    ///     What the delete of the dependents of <paramref name="parent" /> <paramref name="key" /> would be refused for — with
    ///     <paramref name="demandRoles" />, a principal their <c>Delete</c>'s roles refuse thrown out as the delete would.
    /// </summary>
    internal static async Task<IReadOnlyList<FieldFailure>> Refusals(Type parent, object key, bool demandRoles, CancellationToken cancellationToken)
    {
        foreach (var dependents in DeclaredDependents.Of(parent))
        {
            var refused = await dependents.Refusals(key, demandRoles, cancellationToken).ConfigureAwait(false);
            if (refused.Count > 0)
            {
                return refused;
            }
        }

        return [];
    }

    /// <summary>Deletes the dependents of <paramref name="parent" /> <paramref name="key" />, each kind a batch to a transaction.</summary>
    internal static async Task Delete(Type parent, object key, CancellationToken cancellationToken)
    {
        foreach (var dependents in DeclaredDependents.Of(parent))
        {
            await dependents.Delete(key, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Stages the delete of the dependents of <paramref name="parent" /> <paramref name="key" /> on the caller's context.</summary>
    internal static async Task Stage(DbContext context, Type parent, object key, CancellationToken cancellationToken)
    {
        foreach (var dependents in DeclaredDependents.Of(parent))
        {
            await dependents.Stage(context, key, cancellationToken).ConfigureAwait(false);
        }
    }
}
