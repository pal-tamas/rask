using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Rask.Wire;

namespace Rask.Data;

/// <summary>
///     <c>public HasMany&lt;Transaction&gt; Transactions { get; } = [];</c> on <typeparamref name="TParent" />, where
///     <typeparamref name="TDependent" /> is an aggregate of its own whose <c>BelongsTo&lt;TParent&gt;</c> names the parent:
///     the query its <c>HasMany</c> answers, and what deleting the parent does to the rows that name it.
/// </summary>
/// <remarks>
///     Each dependent is deleted as itself — loaded whole, its roles and its <c>DeletionRules()</c> asked, its children with
///     it — never by a cascade the database runs past those rules.
/// </remarks>
/// <typeparam name="TParent">The aggregate declaring the <c>HasMany</c>.</typeparam>
/// <typeparam name="TDependent">The dependent aggregate.</typeparam>
internal sealed class Dependents<
    [DynamicallyAccessedMembers(DataTrimming.Entity)] TParent,
    [DynamicallyAccessedMembers(DataTrimming.Entity)] TDependent>(string property, Func<TParent, HasMany<TDependent>> read)
    : IDependents, IDependentRows<TDependent>
    where TParent : class, IAggregate
    where TDependent : class, IAggregate
{
    private BelongsToDeclaration? _back;

    public Type Parent => typeof(TParent);

    public Type Dependent => typeof(TDependent);

    public string Property => property;

    // The one BelongsTo<TParent> of the dependent: the column its rows name the parent by. Found once the assembly that
    // declares it has registered it, which is before any row is read.
    private BelongsToDeclaration Back => _back ??= FindBack();

    public bool IsBack(Type entity, string column) =>
        entity.IsAssignableFrom(typeof(TDependent)) && string.Equals(Back.KeyName, column, StringComparison.Ordinal);

    public void Bind(object owner) => read((TParent)owner).Bind(owner, this);

    public ModelQuery<TDependent> Of(object owner) =>
        ((IKeyedEntity)owner).Key is { } key
            ? new ModelQuery<TDependent>().Where(BelongsToQueryRewrite.Naming<TDependent>(Back, key))
            : new ModelQuery<TDependent>().Where(static _ => false);

    public async Task<IReadOnlyList<FieldFailure>> Refusals(object key, bool demandRoles, CancellationToken cancellationToken)
    {
        foreach (var dependent in await KeysAsync(key, cancellationToken).ConfigureAwait(false))
        {
            if (await GeneratedModelWrites.Find<TDependent>(dependent, cancellationToken).ConfigureAwait(false) is not { } found)
            {
                continue;
            }

            if (demandRoles)
            {
                WriteRoles.DemandDelete(typeof(TDependent), found);
            }

            var refused = await DryRun.OfDelete(() => Task.FromResult(found), cancellationToken).ConfigureAwait(false);
            if (refused.Count == 0)
            {
                refused = await DependentDeletion.Refusals(typeof(TDependent), dependent, demandRoles, cancellationToken).ConfigureAwait(false);
            }

            if (refused.Count > 0)
            {
                return refused;
            }
        }

        return [];
    }

    public async Task Delete(object key, CancellationToken cancellationToken)
    {
        var reason = $"{typeof(TParent).Name}.{property}: each {typeof(TDependent).Name} goes as itself, " +
                     $"{DependentDeletion.BatchSize} to a transaction";
        foreach (var batch in (await KeysAsync(key, cancellationToken).ConfigureAwait(false)).Chunk(DependentDeletion.BatchSize))
        {
            // A dependent's own dependents go first, as it would take them with it.
            foreach (var dependent in batch)
            {
                await DependentDeletion.Delete(typeof(TDependent), dependent, cancellationToken).ConfigureAwait(false);
            }

            await Db.Transaction(() => DeleteBatchAsync(batch, cancellationToken), reason, cancellationToken: cancellationToken)
                .ConfigureAwait(false);
        }
    }

    public async Task Stage(DbContext context, object key, CancellationToken cancellationToken)
    {
        foreach (var dependent in await KeysAsync(key, cancellationToken).ConfigureAwait(false))
        {
            if (await GeneratedModelWrites.Find<TDependent>(dependent, cancellationToken).ConfigureAwait(false) is not { } found)
            {
                continue;
            }

            await DependentDeletion.Stage(context, typeof(TDependent), dependent, cancellationToken).ConfigureAwait(false);
            WriteRoles.DemandDelete(typeof(TDependent), found);
            await AggregateSave.StageDeleteAsync(context, found, cancellationToken).ConfigureAwait(false);
        }
    }

    // Each loaded whole and staged on one context, saved once: the batch's rules asked together, as one save asks them.
    private static async Task DeleteBatchAsync(object[] keys, CancellationToken cancellationToken)
    {
        var context = Db.CreateContext();
        await using var contextScope = context.ConfigureAwait(false);

        foreach (var key in keys)
        {
            if (await GeneratedModelWrites.Find<TDependent>(key, cancellationToken).ConfigureAwait(false) is not { } found)
            {
                continue;
            }

            WriteRoles.DemandDelete(typeof(TDependent), found);
            await AggregateSave.StageDeleteAsync(context, found, cancellationToken).ConfigureAwait(false);
        }

        await StaleWrite.SaveAsync(context, cancellationToken).ConfigureAwait(false);
    }

    // The keys of the parent's dependents as they are now, in key order: a dependent deleted since is passed over.
    private async Task<List<object>> KeysAsync(object key, CancellationToken cancellationToken)
    {
        var context = Db.CreateContext();
        await using var contextScope = context.ConfigureAwait(false);
        var primaryKey = BulkKeys.Of<TDependent>(context, $"{typeof(TParent).Name}.Delete");
        return await BulkKeys.Read(context.Set<TDependent>().Where(BelongsToQueryRewrite.Naming<TDependent>(Back, key)), primaryKey)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    private BelongsToDeclaration FindBack()
    {
        List<BelongsToDeclaration> back = [];
        for (var type = typeof(TDependent); type is not null; type = type.BaseType)
        {
            back.AddRange(BelongsToKeys.DeclaredBy(type).Where(static d => d.Aggregate.IsAssignableFrom(typeof(TParent))));
        }

        return back is [var one]
            ? one
            : throw new InvalidOperationException(
                $"{typeof(TParent).Name}.{property} holds the {typeof(TDependent).Name}s that name it, and " +
                (back.Count == 0
                    ? $"{typeof(TDependent).Name} names no {typeof(TParent).Name}: declare 'public BelongsTo<{typeof(TParent).Name}>? {typeof(TParent).Name} {{ get; private set; }}' on it."
                    : $"{typeof(TDependent).Name} names it {back.Count} times ({string.Join(", ", back.Select(static d => d.Property))}): keep one."));
    }
}
