using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata;
using Rask.Cqrs;
using Rask.Wire;

namespace Rask.Data;

/// <summary>
///     Before a save: every reference a <see cref="IBelongsTo{TTenant}" /> row sets to another tenant-scoped table names a row of
///     the tenant in flight — never one of another tenant's, and never one that is not there — or the save is refused
///     with a <see cref="RaskValidationException" /> under the reference's field.
/// </summary>
/// <remarks>
///     <para>
///         The database's foreign key only says the row exists, in any tenant, so without this a form posting another
///         tenant's id — or a method handed one — links across tenants. A reference is asked about only when the save
///         sets it: on an added row, or a changed one whose key changed. A row the context is adding in the same save is
///         the tenant's by construction and asks nothing.
///     </para>
///     <para>
///         <b>One query per referenced table per save</b>, through that table's own filters — the tenant's (a child's
///         and a <see cref="IBelongsToTenantThrough{TParent}" /> aggregate's through its parent) and the soft delete's — for
///         every key the save sets to it at once: <c>WHERE Id IN (…)</c>. A key of several columns is asked row by row.
///     </para>
///     <para>
///         The sentence is the relationship's <c>WhenMissing("…")</c>, else the referenced entity's, else "No such company."
///         (<see cref="MissingSentence" />) — the same for a row that is not there and one of another tenant's, and the
///         same the foreign key's refusal is told in (<see cref="MissingReference" />), so the answer never says another
///         tenant has it. <see cref="Tenant.Across" /> is the deliberate way round.
///     </para>
///     <para>
///         A set write — <c>X.UpdateWhere</c> — passes no save, so it asks the same of what it wrote: when its setters write
///         a reference's column, the rows it changed are read back inside its transaction and refused the same way
///         (<see cref="RefuseWrittenAsync{T}" />), the statement rolling back with them. Every other write — a step, the
///         generated <c>Create</c>/<c>Update</c>, a form's, <c>UpdateEach</c> — is a save, and asks here.
///     </para>
///     <para>
///         A row of NO tenant — <c>TenantId</c> NULL: an administrator's account, which belongs to no customer — is
///         nobody's to keep apart, so any tenant may name it: a note an administrator writes inside
///         <c>Tenant.Use(partner)</c> names its author and saves. It is asked only for a key the tenant's own read
///         missed, so a save that names the tenant's rows asks nothing more.
///     </para>
/// </remarks>
internal static class ReferencedTenantCheck
{
    /// <summary>The relationship annotation <c>WhenMissing("…")</c> writes.</summary>
    internal const string RelationshipAnnotation = "Rask:WhenMissingMessage";

    /// <summary>The entity type annotation <c>WhenMissing("…")</c> writes.</summary>
    internal const string EntityAnnotation = "Rask:WhenMissingEntityMessage";

    private static readonly MethodInfo FoundMethod =
        ((MethodCallExpression)((Expression<Func<Task<HashSet<object>>>>)(() => FoundAsync<object, object>(null!, null!, null!, false, default))).Body)
        .Method.GetGenericMethodDefinition();

    // The references each entity type's save checks, read once off the model.
    private static readonly ConditionalWeakTable<IEntityType, IForeignKey[]> Checked = [];

    // Every reference each entity type's dry run checks, read once off the model: with a tenant to read in, and without.
    private static readonly ConditionalWeakTable<IEntityType, IForeignKey[]> Every = [];
    private static readonly ConditionalWeakTable<IEntityType, IForeignKey[]> EveryUnpartitioned = [];

    // Whether a model has any reference to check: a save of one that has none asks nothing.
    private static readonly ConditionalWeakTable<IModel, StrongBox<bool>> Models = [];

    /// <summary>Refuses the save when a reference it sets names no row the tenant in flight reads.</summary>
    /// <exception cref="RaskValidationException">One does: a failure under each such reference's field.</exception>
    internal static async Task RefuseAsync(DbContext context, CancellationToken cancellationToken)
    {
        if (await FailuresAsync(context, cancellationToken).ConfigureAwait(false) is { Count: > 0 } failures)
        {
            throw new RaskValidationException(failures);
        }
    }

    /// <summary>
    ///     What the save of what <paramref name="context" /> tracks would be refused for: a failure under each reference
    ///     it sets that names no row the tenant in flight reads, empty when none does. What a dry run asks, too.
    /// </summary>
    internal static Task<List<FieldFailure>> FailuresAsync(DbContext context, CancellationToken cancellationToken)
    {
        if (!TenantReads ||
            !Models.GetValue(context.Model, static m => new(m.GetEntityTypes().Any(t => KeysOf(t).Length > 0))).Value)
        {
            return Task.FromResult(new List<FieldFailure>());
        }

        return FailuresAsync(context, KeysOf, cancellationToken);
    }

    /// <summary>
    ///     What a dry run of the save asks: every reference it sets that names no row — the tenant's tables through the
    ///     tenant's filter, every other table as its foreign key would at the save, which a dry run never reaches.
    /// </summary>
    internal static Task<List<FieldFailure>> EveryFailureAsync(DbContext context, CancellationToken cancellationToken) =>
        FailuresAsync(context, ReferencesOf, cancellationToken);

    private static async Task<List<FieldFailure>> FailuresAsync(
        DbContext context, Func<IEntityType, IForeignKey[]> keysOf, CancellationToken cancellationToken)
    {
        var asked = Asked(context, keysOf);
        var failures = new List<FieldFailure>();
        var said = new HashSet<string>(StringComparer.Ordinal);

        foreach (var (principalKey, rows) in asked)
        {
            var missing = await MissingAsync(context, principalKey, [.. rows.Select(static r => r.Values)], cancellationToken)
                .ConfigureAwait(false);

            foreach (var (entry, key, values) in rows.Where(r => missing.Contains(Joined(r.Values))))
            {
                var fields = FieldsOf(context, entry, key);
                if (said.Add(string.Join('\u001f', fields)))
                {
                    failures.Add(new FieldFailure(SentenceOf(key, values), fields, Source: key.GetConstraintName()));
                }
            }
        }

        return failures;
    }

    /// <summary>
    ///     Whether <paramref name="values" />, set to <paramref name="key" />, name no row the tenant in flight reads — what
    ///     a form over the dependent asks of one reference as its field is left. False with no tenant to ask in.
    /// </summary>
    internal static async Task<bool> MissesAsync(DbContext context, IForeignKey key, object?[] values, CancellationToken cancellationToken) =>
        (TenantReads || !TenantParents.IsPartitioned(key.PrincipalEntityType.ClrType)) &&
        (await MissingAsync(context, key.PrincipalKey, [values], cancellationToken).ConfigureAwait(false)).Count > 0;

    /// <summary>
    ///     The references an <c>UpdateWhere</c> may point elsewhere: those whose column its setters write — all of them when
    ///     the setters cannot be read (<paramref name="touched" /> null). Empty with no tenant to read in, as for a save.
    /// </summary>
    internal static IForeignKey[] SetByStatement(IEntityType type, IReadOnlyCollection<string>? touched) =>
        !TenantReads
            ? []
            : [.. KeysOf(type).Where(key => touched is null || key.Properties.Any(p =>
                touched.Contains(p.Name, StringComparer.Ordinal) || touched.Contains(BelongsToRelationships.FieldOf(p), StringComparer.Ordinal)))];

    /// <summary>
    ///     Refuses what an <c>UpdateWhere</c> wrote when one of <paramref name="references" /> on <paramref name="rows" /> — the
    ///     rows it wrote, read back inside its transaction — names no row the tenant in flight reads: the same question, and the
    ///     same sentence under the same field, a save asks of each row (<see cref="RefuseAsync" />). Thrown inside the write's
    ///     transaction, so the statement rolls back with it.
    /// </summary>
    /// <exception cref="RaskValidationException">One does.</exception>
    internal static async Task RefuseWrittenAsync<T>(
        DbContext context, IReadOnlyList<IForeignKey> references, IQueryable<T> rows, CancellationToken cancellationToken)
        where T : class
    {
        var failures = new List<FieldFailure>();
        foreach (var key in references)
        {
            var named = (await ValuesOf(rows, key, cancellationToken).ConfigureAwait(false))
                .Where(static values => values.All(static v => v is not null))
                .ToList();
            if (named.Count == 0)
            {
                continue;
            }

            var missing = await MissingAsync(context, key.PrincipalKey, named, cancellationToken).ConfigureAwait(false);
            if (named.FirstOrDefault(values => missing.Contains(Joined(values))) is { } first)
            {
                failures.Add(new FieldFailure(
                    SentenceOf(key, first), [.. key.Properties.Select(BelongsToRelationships.FieldOf)], Source: key.GetConstraintName()));
            }
        }

        if (failures.Count > 0)
        {
            throw new RaskValidationException(failures);
        }
    }

    // SELECT the key's columns FROM rows: what each row now holds in them — one column as BulkKeys reads a key, several as
    // an array of them.
    private static async Task<List<object?[]>> ValuesOf<T>(IQueryable<T> rows, IForeignKey key, CancellationToken cancellationToken)
        where T : class
    {
        var row = Expression.Parameter(typeof(T), "row");
        if (key.Properties is [var only])
        {
            var value = Expression.Lambda<Func<T, object?>>(Expression.Convert(StoredProperty.Of(row, only), typeof(object)), row);
            var values = await rows.Select(value).ToListAsync(cancellationToken).ConfigureAwait(false);
            return [.. values.Select(static v => new[] { v })];
        }

        var columns = Expression.NewArrayInit(
            typeof(object), key.Properties.Select(p => Expression.Convert(StoredProperty.Of(row, p), typeof(object))));
        return await rows.Select(Expression.Lambda<Func<T, object?[]>>(columns, row)).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    // Every reference the save sets, by the key of the table it points at; a row added beside it is left out.
    private static Dictionary<IKey, List<(EntityEntry Entry, IForeignKey Key, object?[] Values)>> Asked(
        DbContext context, Func<IEntityType, IForeignKey[]> keysOf)
    {
        var asked = new Dictionary<IKey, List<(EntityEntry, IForeignKey, object?[])>>();

        foreach (var entry in context.ChangeTracker.Entries())
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified))
            {
                continue;
            }

            foreach (var key in keysOf(entry.Metadata))
            {
                if (SetBy(entry, key) is not { } values ||
                    TrackedPrincipals.Find(context, key, values) is { State: EntityState.Added } ||
                    GivenIds.WasFound(key.PrincipalEntityType, values))
                {
                    continue;
                }

                if (!asked.TryGetValue(key.PrincipalKey, out var rows))
                {
                    asked[key.PrincipalKey] = rows = [];
                }

                rows.Add((entry, key, values));
            }
        }

        return asked;
    }

    // The references to another tenant-scoped table a row that belongs to a tenant holds — not the one that holds a child in its
    // aggregate, whose tenant is its parent's (ParentTenantCheck).
    internal static IForeignKey[] KeysOf(IEntityType entityType) =>
        Checked.GetValue(entityType, static type =>
            !ConventionRegistry.IsPerTenant(type.ClrType)
                ? []
                : [.. type.GetForeignKeys().Where(key =>
                    !key.PrincipalEntityType.IsOwned() &&
                    TenantParents.IsPartitioned(key.PrincipalEntityType.ClrType) &&
                    !(key.PrincipalToDependent is not null && !typeof(IAggregate).IsAssignableFrom(type.ClrType)))]);

    // Whether the work in flight reads one tenant's rows: what a reference to a tenant's table is asked through.
    private static bool TenantReads => !Tenant.IsAcrossTenants && !Tenant.IsUnresolved;

    /// <summary>
    ///     Every reference a row holds to another table — not the one holding a child to its parent, not an owned part,
    ///     not the tenant's own column — and, with no tenant to read in, only those to a table no tenant partitions.
    /// </summary>
    internal static IForeignKey[] ReferencesOf(IEntityType entityType) =>
        TenantReads
            ? Every.GetValue(entityType, static type => [.. ReferencesHeldBy(type)])
            : EveryUnpartitioned.GetValue(entityType, static type =>
                [.. ReferencesHeldBy(type).Where(static key => !TenantParents.IsPartitioned(key.PrincipalEntityType.ClrType))]);

    private static IEnumerable<IForeignKey> ReferencesHeldBy(IEntityType type) =>
        type.GetForeignKeys().Where(key =>
            !key.IsOwnership &&
            !key.PrincipalEntityType.IsOwned() &&
            !(key.PrincipalToDependent is not null && !typeof(IAggregate).IsAssignableFrom(type.ClrType)) &&
            !key.Properties.Any(static p => string.Equals(p.Name, Columns.TenantId, StringComparison.Ordinal)));

    // The key's values the save writes, when it sets them: every one of an added row's, a changed row's only when one
    // of them changed. Null for a reference left as it was, or one with a NULL part.
    internal static object?[]? SetBy(EntityEntry entry, IForeignKey key)
    {
        var values = new object?[key.Properties.Count];
        var changed = entry.State == EntityState.Added;

        for (var i = 0; i < values.Length; i++)
        {
            var property = entry.Property(key.Properties[i].Name);
            values[i] = property.CurrentValue;

            if (values[i] is null)
            {
                return null;
            }

            changed |= property.IsModified && !Equals(property.OriginalValue, values[i]);
        }

        return changed ? values : null;
    }

    // The value tuples of `values` no row of the principal table answers to, as Joined spells them.
    internal static async Task<HashSet<string>> MissingAsync(
        DbContext context, IKey principalKey, List<object?[]> values, CancellationToken cancellationToken)
    {
        var distinct = values.DistinctBy(Joined, StringComparer.Ordinal).ToList();
        var missing = new HashSet<string>(StringComparer.Ordinal);

        if (principalKey.Properties is [var only])
        {
            var principal = principalKey.DeclaringEntityType;
            var found = await Found(context, principal, only, [.. distinct.Select(static v => v[0]!)], ownerless: false, cancellationToken)
                .ConfigureAwait(false);
            var unseen = distinct.Where(v => !found.Contains(v[0]!)).ToList();

            // A row of no tenant — an administrator's account — is nobody's to keep apart, so any tenant may name it.
            if (unseen.Count > 0 && principal.FindProperty(Columns.TenantId) is not null && ConventionRegistry.IsPerTenant(principal.ClrType))
            {
                found = await Found(context, principal, only, [.. unseen.Select(static v => v[0]!)], ownerless: true, cancellationToken)
                    .ConfigureAwait(false);
                unseen.RemoveAll(v => found.Contains(v[0]!));
            }

            missing.UnionWith(unseen.Select(Joined));
            return missing;
        }

        // A key of several columns: rare enough to ask row by row, through the parent check's own question.
        var reference = principalKey.GetReferencingForeignKeys().First();
        foreach (var tuple in distinct)
        {
            if (!await ParentTenantCheck.VisibleAsync(context, reference, tuple, cancellationToken).ConfigureAwait(false))
            {
                missing.Add(Joined(tuple));
            }
        }

        return missing;
    }

    [UnconditionalSuppressMessage("Trimming", "IL2060",
        Justification = "The type arguments are a mapped entity type and its key's type, which EF Core already roots.")]
    [UnconditionalSuppressMessage("AOT", "IL3050",
        Justification = "As above: a mapped entity type, always a reference type, and its key's own type.")]
    private static Task<HashSet<object>> Found(
        DbContext context, IReadOnlyEntityType principal, IProperty key, List<object> ids, bool ownerless, CancellationToken cancellationToken) =>
        (Task<HashSet<object>>)FoundMethod.MakeGenericMethod(principal.ClrType, key.ClrType)
            .Invoke(null, [context, key, ids, ownerless, cancellationToken])!;

    // SELECT Key FROM Principal WHERE Key IN (…), through the principal's filters: the keys the tenant in flight reads.
    // Ownerless, the tenant's filter is lifted for the rows whose TenantId is NULL; the soft delete's still stands.
    private static async Task<HashSet<object>> FoundAsync<[DynamicallyAccessedMembers(DataTrimming.Entity)] TEntity, TKey>(
        DbContext context, IProperty key, List<object> ids, bool ownerless, CancellationToken cancellationToken)
        where TEntity : class
    {
        var typed = new StrongBox<List<TKey>>([.. ids.Cast<TKey>()]);
        var row = Expression.Parameter(typeof(TEntity), "row");
        var stored = StoredProperty.Of(row, key);
        Expression held = Expression.Call(Expression.Field(Expression.Constant(typed), Keys<TKey>.Value), Keys<TKey>.Contains, stored);
        var rows = context.Set<TEntity>().AsNoTracking();

        // A shared row is any tenant's to name — naming it is how a tenant comes to use it — so only its soft delete asks.
        if (ConventionRegistry.IsShared(typeof(TEntity)))
        {
            rows = rows.IgnoreQueryFilters([ModelBuilderExtensions.TenantFilter]);
        }

        if (ownerless)
        {
            var tenant = key.DeclaringType.ContainingEntityType.FindProperty(Columns.TenantId)!;
            held = Expression.AndAlso(held, Expression.Equal(StoredProperty.Of(row, tenant), Expression.Constant(null, tenant.ClrType)));
            rows = rows.IgnoreQueryFilters([ModelBuilderExtensions.TenantFilter]);
        }

        var found = await rows
            .Where(Expression.Lambda<Func<TEntity, bool>>(held, row))
            .Select(Expression.Lambda<Func<TEntity, TKey>>(stored, row))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return [.. found.Select(static k => (object)k!)];
    }

    // The list a query asks the keys of, and how it asks: a field of a box, so the list is a parameter of the SQL.
    private static class Keys<TKey>
    {
        internal static readonly FieldInfo Value = typeof(StrongBox<List<TKey>>).GetField(nameof(StrongBox<List<TKey>>.Value))!;

        internal static readonly MethodInfo Contains =
            ((MethodCallExpression)((Expression<Func<List<TKey>, TKey, bool>>)((list, key) => list.Contains(key))).Body).Method;
    }

    // The form's fields for the reference: its properties, under the row's place on its aggregate's form.
    internal static List<string> FieldsOf(DbContext context, EntityEntry entry, IForeignKey key)
    {
        var row = RowPath.Of(context, entry);
        return [.. key.Properties.Select(p => row + BelongsToRelationships.FieldOf(p))];
    }

    /// <summary>
    ///     What a reference through <paramref name="key" /> holding <paramref name="values" /> that names no row says: the
    ///     relationship's sentence — its function's (<see cref="MissingNaming" />), then its string — then the referenced
    ///     entity's, in the same order, then the catalog's.
    /// </summary>
    internal static string SentenceOf(IForeignKey key, IReadOnlyList<object?> values) =>
        MissingNaming.OfRelationship(key, values)
        ?? key.FindAnnotation(RelationshipAnnotation)?.Value as string
        ?? MissingNaming.OfEntity(key, values)
        ?? key.PrincipalEntityType.FindAnnotation(EntityAnnotation)?.Value as string
        ?? MissingSentence.Of(key);

    /// <summary>
    ///     What an id of <paramref name="principal" /> that names no row says: its <c>WhenMissing(id =&gt; …)</c>, its
    ///     <c>WhenMissing("…")</c>, else "No such …", called <paramref name="name" /> where the parameter has one.
    /// </summary>
    internal static string SentenceOf(IReadOnlyEntityType principal, object id, string? name) =>
        MissingNaming.OfEntity(principal, [id])
        ?? principal.FindAnnotation(EntityAnnotation)?.Value as string
        ?? MissingSentence.Of(principal.ClrType, name);

    internal static string Joined(object?[] values) => string.Join('\u001f', values);
}
