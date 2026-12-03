using System.Diagnostics.CodeAnalysis;
using Rask.Cqrs;
using Rask.Wire;

namespace Rask.Data;

/// <summary>
///     Deleting an aggregate that holds other aggregates as its dependents (<c>HasMany&lt;Transaction&gt;</c>, each
///     <c>Transaction</c> naming it by its <c>BelongsTo</c>): the parent's own rules first, then every dependent's — nothing is
///     deleted when any refuses — then the parent's one <c>DELETE</c>, which the database cascades to the dependents and
///     their children.
/// </summary>
/// <remarks>
///     <para>
///         A dependent whose <c>DeletionRules()</c> says nothing but <c>Problem.When(() =&gt; …, "…")</c> is asked set-based:
///         one <c>SELECT COUNT(*)</c> of the rows that would refuse, under the tenant in flight, and the refusal says how many.
///         Any other rule is asked of each dependent, loaded whole, in a read pass. Either way the delete itself is the
///         parent's row alone; the reference of each dependent to it is <c>ON DELETE CASCADE</c>.
///     </para>
///     <para>
///         A parent that only soft-deletes (<see cref="ISoftDeletes" />) keeps its row, so it keeps its dependents too, and
///         asks none of their rules.
///     </para>
/// </remarks>
internal static class DependentDeletion
{
    /// <summary>Whether <paramref name="parent" />'s delete deletes its row, and with it the dependents it holds.</summary>
    internal static bool Cascades(Type parent) =>
        DeclaredDependents.Of(parent).Length > 0 && !ConventionRegistry.Has(parent, TraitSet.SoftDelete);

    /// <summary>Asks the parent's rules, then its dependents': what comes before the parent's own delete.</summary>
    /// <exception cref="RaskValidationException">The parent or a dependent refuses, or the parent moved past <paramref name="version" />.</exception>
    /// <exception cref="ForbiddenException">The principal holds none of the roles of a dependent's <c>Delete</c>.</exception>
    internal static async Task Check<[DynamicallyAccessedMembers(DataTrimming.Entity)] TParent>(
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
    }

    /// <summary>
    ///     What the dependents of <paramref name="parent" /> <paramref name="key" /> would refuse its delete for — with
    ///     <paramref name="demandRoles" />, a principal their <c>Delete</c>'s roles refuse thrown out as the delete would.
    /// </summary>
    internal static async Task<IReadOnlyList<FieldFailure>> Refusals(Type parent, object key, bool demandRoles, CancellationToken cancellationToken)
    {
        var context = Db.CreateContext();
        await using var contextScope = context.ConfigureAwait(false);
        foreach (var dependents in DeclaredDependents.Of(parent))
        {
            var refused = await dependents.Refusals(context, key, demandRoles, cancellationToken).ConfigureAwait(false);
            if (refused.Count > 0)
            {
                return refused;
            }
        }

        return [];
    }
}
