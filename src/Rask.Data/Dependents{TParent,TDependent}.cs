using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore;
using Rask.Wire;

namespace Rask.Data;

/// <summary>
///     <c>public HasMany&lt;Transaction&gt; Transactions { get; } = [];</c> on <typeparamref name="TParent" />, where
///     <typeparamref name="TDependent" /> is an aggregate of its own whose <c>BelongsTo&lt;TParent&gt;</c> names the parent:
///     the query its <c>HasMany</c> answers, and what deleting the parent does to the rows that name it.
/// </summary>
/// <remarks>
///     The database deletes the dependents: their reference to the parent cascades (<c>ON DELETE CASCADE</c>), and so do
///     their children's to them. What Rask asks before the parent's one <c>DELETE</c> is their rules — every row at once
///     when they are only <c>Problem.When(…)</c>, each loaded row otherwise — their locks and the roles of their delete.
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

    public Task<IReadOnlyList<FieldFailure>> Refusals(DbContext context, object key, bool demandRoles, CancellationToken cancellationToken) =>
        RefusedAsync(context, context.Set<TDependent>().Where(BelongsToQueryRewrite.Naming<TDependent>(Back, key)), demandRoles, cancellationToken);

    public Task<IReadOnlyList<FieldFailure>> RefusalsUnder(
        DbContext context, IQueryable parents, bool demandRoles, CancellationToken cancellationToken)
    {
        var parentKey = context.Model.FindEntityType(typeof(TParent))!.FindPrimaryKey()!.Properties[0];
        var rows = context.Set<TDependent>()
            .Where(BelongsToQueryRewrite.NamingAny<TDependent, TParent>(Back, (IQueryable<TParent>)parents, parentKey));
        return RefusedAsync(context, rows, demandRoles, cancellationToken);
    }

    // The dependents' own rules — counted in SQL when they are only Problem.When(…), asked of each loaded row otherwise —
    // then their locks, then their own dependents', under them.
    private static async Task<IReadOnlyList<FieldFailure>> RefusedAsync(
        DbContext context, IQueryable<TDependent> rows, bool demandRoles, CancellationToken cancellationToken)
    {
        if (demandRoles)
        {
            WriteAuthorization.DemandNow(typeof(TDependent), aggregate: null, WriteAuthorization.Delete);
        }

        var refused = await OwnRulesAsync(context, rows, cancellationToken).ConfigureAwait(false);
        if (refused.Count == 0 && !AskedOfEach)
        {
            refused = await LockedAsync(context, rows, cancellationToken).ConfigureAwait(false);
        }

        if (refused.Count > 0)
        {
            return refused;
        }

        foreach (var dependents in DeclaredDependents.Of(typeof(TDependent)))
        {
            refused = await dependents.RefusalsUnder(context, rows, demandRoles, cancellationToken).ConfigureAwait(false);
            if (refused.Count > 0)
            {
                return refused;
            }
        }

        return [];
    }

    // A rule asked of each loaded row is asked by a dry run of its delete, which asks its locks too.
    private static bool AskedOfEach =>
        GeneratedDomainRules.Of(typeof(TDependent))?.ValidateDelete is not null &&
        !GeneratedDomainRules.HasQueryShapedDeletionRules(typeof(TDependent));

    private static async Task<IReadOnlyList<FieldFailure>> OwnRulesAsync(
        DbContext context, IQueryable<TDependent> rows, CancellationToken cancellationToken)
    {
        if (GeneratedDomainRules.Of(typeof(TDependent))?.ValidateDelete is null)
        {
            return [];
        }

        return AskedOfEach
            ? await AskedOfEachAsync(context, rows, cancellationToken).ConfigureAwait(false)
            : await CountedAsync(rows, cancellationToken).ConfigureAwait(false);
    }

    // One COUNT of the rows any Problem.When(…) refuses; only when some do, one per rule, to say each with its count.
    private static async Task<IReadOnlyList<FieldFailure>> CountedAsync(IQueryable<TDependent> rows, CancellationToken cancellationToken)
    {
        var rules = await QueryShapedDeletion<TDependent>.RulesAsync(cancellationToken).ConfigureAwait(false);
        if (rules.Count == 0)
        {
            return [];
        }

        var count = await rows.CountAsync(QueryShapedDeletion<TDependent>.AnyOf(rules), cancellationToken).ConfigureAwait(false);
        if (count == 0)
        {
            return [];
        }

        if (rules.Count == 1)
        {
            return [Refused(rules[0].Message, count)];
        }

        List<FieldFailure> failures = [];
        foreach (var rule in rules)
        {
            if (await rows.CountAsync(rule.Refused, cancellationToken).ConfigureAwait(false) is > 0 and var each)
            {
                failures.Add(Refused(rule.Message, each));
            }
        }

        return failures;
    }

    // The rule's own words, and how many dependents it holds back.
    private static FieldFailure Refused(string message, int count) =>
        new($"{message} ({count})", [], Source: $"{typeof(TDependent).Name}.DeletionRules()");

    // A rule that is no condition of the row's columns is asked of each dependent, loaded whole, as its own delete asks it.
    private static async Task<IReadOnlyList<FieldFailure>> AskedOfEachAsync(
        DbContext context, IQueryable<TDependent> rows, CancellationToken cancellationToken)
    {
        var primaryKey = BulkKeys.Of<TDependent>(context, $"{typeof(TDependent).Name}.DeletionRules()");
        var keys = await BulkKeys.Read(rows, primaryKey).ToListAsync(cancellationToken).ConfigureAwait(false);
        foreach (var key in keys)
        {
            if (await GeneratedModelWrites.FindOrDefault<TDependent>(key, cancellationToken).ConfigureAwait(false) is not { } found)
            {
                continue;
            }

            var refused = await DryRun.OfDelete(() => Task.FromResult(found), cancellationToken).ConfigureAwait(false);
            if (refused.Count > 0)
            {
                return refused;
            }
        }

        return [];
    }

    // The dependents' declared locks (LockedBy), one query each over all of them, as a set delete asks them.
    private static async Task<IReadOnlyList<FieldFailure>> LockedAsync(
        DbContext context, IQueryable<TDependent> rows, CancellationToken cancellationToken)
    {
        var locks = ParentLocks.Of(typeof(TDependent));
        if (locks.IsEmpty)
        {
            return [];
        }

        var type = context.Model.FindEntityType(typeof(TDependent))!;
        List<FieldFailure> failures = [];
        foreach (var rule in locks)
        {
            if (await rule.CheckSet(context, type, rows, LockedWriteKind.Delete, touched: null, cancellationToken).ConfigureAwait(false) is { } failure)
            {
                failures.Add(failure);
            }
        }

        return failures;
    }

    private BelongsToDeclaration FindBack()
    {
        List<BelongsToDeclaration> back = [];
        for (var type = typeof(TDependent); type is not null; type = type.BaseType)
        {
            back.AddRange(BelongsToKeys.DeclaredBy(type).Where(static d => !d.IsComputed && d.Aggregate.IsAssignableFrom(typeof(TParent))));
        }

        if (back is [var one])
        {
            return one;
        }

        var why = back.Count == 0
            ? $"{typeof(TDependent).Name} names no {typeof(TParent).Name}: declare 'public BelongsTo<{typeof(TParent).Name}>? {typeof(TParent).Name} {{ get; private set; }}' on it."
            : $"{typeof(TDependent).Name} names it {back.Count} times ({string.Join(", ", back.Select(static d => d.Property))}): keep one.";
        throw new InvalidOperationException($"{typeof(TParent).Name}.{property} holds the {typeof(TDependent).Name}s that name it, and {why}");
    }
}
