using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using Rask.Values;

namespace Rask.Data;

/// <summary>
///     The traits each entity type says, as the generator read them — a child of a root that
///     <see cref="IBelongsTo{TTenant}" /> is registered partitioned too: tenancy is the aggregate's.
/// </summary>
/// <remarks>
///     <para>
///         Populated by generated <c>[ModuleInitializer]</c> code, and consulted by
///         <see cref="ModelBuilderExtensions.ApplyRaskConventions(Microsoft.EntityFrameworkCore.ModelBuilder)" />,
///         the interceptors and the generated writes.
///     </para>
///     <para>
///         Read at COMPILE time and registered here, the answer travels as generated code that nothing can trim
///         away, and the generator's rule for a child's tenancy is the one rule there is.
///     </para>
///     <para>
///         An entity that registers nothing carries nothing: no timestamps, no version, no archive.
///     </para>
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class ConventionRegistry
{
    private static readonly ConcurrentDictionary<Type, TraitSet> DeclaredTraits = new();
    private static readonly ConcurrentDictionary<Type, Type> DeclaredTenantKeys = new();
    private static readonly ConcurrentDictionary<Type, List<ValueCollection>> DeclaredCollections = new();
    private static readonly ConcurrentDictionary<Type, List<ChildField>> DeclaredChildFields = new();
    private static readonly ConcurrentDictionary<Type, Type> DeclaredTenants = new();
    private static readonly ConcurrentDictionary<Type, ArchivedAtAccess> DeclaredArchivedAt = new();
    private static readonly ConcurrentDictionary<Type, Action<object, Moment>> DeclaredUnsetStamps = new();
    private static readonly ConcurrentDictionary<Type, ConcurrentDictionary<string, InitializerDefault>> DeclaredDefaults = new();

    /// <summary>Records the traits <paramref name="entity" /> named. Called by generated code.</summary>
    /// <param name="entity">The entity type.</param>
    /// <param name="traits">What it says, and its root's tenancy for a child.</param>
    public static void Declare(Type entity, TraitSet traits)
    {
        ArgumentNullException.ThrowIfNull(entity);
        DeclaredTraits[entity] = traits;
    }

    /// <summary>
    ///     Records the tenant aggregate <c>IBelongsTo&lt;TTenant&gt;</c> names: the table whose key the entity's
    ///     <c>TenantId</c> refers to. Called by generated code.
    /// </summary>
    /// <param name="entity">The entity type.</param>
    /// <param name="tenant">The tenant aggregate.</param>
    public static void DeclareTenant(Type entity, Type tenant)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(tenant);
        DeclaredTenants[entity] = tenant;
    }

    /// <summary>
    ///     Records the key type of the tenant <c>IBelongsTo&lt;TTenant&gt;</c> names, when it is not a <see cref="Guid" />,
    ///     for an aggregate that does not declare its <c>TenantId</c>. Called by generated code.
    /// </summary>
    /// <param name="entity">The entity type.</param>
    /// <param name="key"><see cref="int" />, <see cref="long" />, or the tenant's typed id.</param>
    public static void DeclareTenantKey(Type entity, Type key)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(key);
        DeclaredTenantKeys[entity] = key;
    }

    /// <summary>
    ///     Records a collection of values <paramref name="entity" /> holds, for
    ///     <see cref="ModelBuilderExtensions.ApplyRaskConventions(Microsoft.EntityFrameworkCore.ModelBuilder)" /> to map. Called by generated code.
    /// </summary>
    /// <param name="entity">The entity type holding the collection.</param>
    /// <param name="property">The property's name — <c>Tags</c>, <c>Stops</c>.</param>
    /// <param name="field">
    ///     The backing field generated code writes through, or null when the property itself is writable.
    /// </param>
    /// <param name="element">
    ///     The value object's type when the collection holds value objects, which makes it a JSON column;
    ///     null when it holds plain values, which makes it a primitive collection.
    /// </param>
    /// <remarks>
    ///     Settled at compile time rather than reflected over: deciding at runtime whether an element type is a
    ///     value object would mean a second implementation of a rule the generator already applies, free to
    ///     disagree with it.
    /// </remarks>
    public static void DeclareCollection(
        Type entity, string property, string? field, [DynamicallyAccessedMembers(DataTrimming.Entity)] Type? element)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentException.ThrowIfNullOrEmpty(property);

        DeclaredCollections.GetOrAdd(entity, static _ => []).Add(new ValueCollection(property, field, element));
    }

    /// <summary>
    ///     Records the field behind a collection of children that EF Core's convention cannot pair with the
    ///     navigation by name — <c>_items</c> behind <c>Lines</c> — on the aggregate or on one of its bases. Called by
    ///     generated code.
    /// </summary>
    /// <param name="aggregate">The entity type holding the children.</param>
    /// <param name="navigation">The navigation's name — <c>Lines</c>.</param>
    /// <param name="field">The field it hands out — <c>_items</c>.</param>
    /// <remarks>
    ///     Without it a navigation that hands out a read-only view (<c>_items.AsReadOnly()</c>) has nothing EF Core
    ///     can add a loaded row to, and the first load of the aggregate fails.
    /// </remarks>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static void DeclareChildField(Type aggregate, string navigation, string field)
    {
        ArgumentNullException.ThrowIfNull(aggregate);
        ArgumentException.ThrowIfNullOrEmpty(navigation);
        ArgumentException.ThrowIfNullOrEmpty(field);

        DeclaredChildFields.GetOrAdd(aggregate, static _ => []).Add(new ChildField(navigation, field));
    }

    /// <summary>
    ///     Records a <see cref="References{TTarget}" /> property: <paramref name="property" /> on
    ///     <typeparamref name="TEntity" />, mapped as the column <c>{property}Id</c> of <typeparamref name="TKey" /> and the
    ///     relationship to <typeparamref name="TTarget" />'s key. Called by generated code.
    /// </summary>
    /// <typeparam name="TEntity">The entity declaring the reference.</typeparam>
    /// <typeparam name="TTarget">The aggregate, or the entity inside another aggregate, referred to.</typeparam>
    /// <typeparam name="TKey">The column's type: its key, nullable when the reference is optional.</typeparam>
    /// <param name="property">The reference's name — <c>Vehicle</c>.</param>
    /// <param name="optional">Whether the reference may be empty.</param>
    /// <param name="read">Reads the reference.</param>
    /// <param name="write">Writes it, through its setter whatever its access.</param>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static void DeclareReferences<
        [DynamicallyAccessedMembers(DataTrimming.Entity)] TEntity,
        [DynamicallyAccessedMembers(DataTrimming.Entity)] TTarget,
        [DynamicallyAccessedMembers(DataTrimming.Entity)] TKey>(
        string property,
        bool optional,
        Func<TEntity, References<TTarget>?> read,
        Action<TEntity, References<TTarget>?> write)
        where TEntity : class
        where TTarget : class, IEntity
    {
        ArgumentException.ThrowIfNullOrEmpty(property);
        ArgumentNullException.ThrowIfNull(read);
        ArgumentNullException.ThrowIfNull(write);
        ReferencesRelationships.Declare<TEntity, TTarget, TKey>(property, optional, read, write);
    }

    /// <summary>
    ///     Records a <see cref="ReferencesMany{TTarget}" /> property: <paramref name="property" /> on <typeparamref name="TOwner" />,
    ///     mapped as the table <c>{Owner}{property}</c> of <typeparamref name="TRow" />, keyed by the owner's id of
    ///     <typeparamref name="TOwnerKey" /> and the target's of <typeparamref name="TTargetKey" />, and reached through the
    ///     hidden navigation <paramref name="navigation" />. Called by generated code.
    /// </summary>
    /// <typeparam name="TOwner">The aggregate declaring the set.</typeparam>
    /// <typeparam name="TTarget">The aggregate the set refers to.</typeparam>
    /// <typeparam name="TRow">The row type Rask generated for the set.</typeparam>
    /// <typeparam name="TOwnerKey">The owner's key type.</typeparam>
    /// <typeparam name="TTargetKey">The target's key type.</typeparam>
    /// <param name="property">The set's name — <c>Cards</c>.</param>
    /// <param name="navigation">The generated property that hands EF Core the rows.</param>
    /// <param name="read">Reads the set.</param>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static void DeclareReferencesMany<
        [DynamicallyAccessedMembers(DataTrimming.Entity)] TOwner,
        [DynamicallyAccessedMembers(DataTrimming.Entity)] TTarget,
        [DynamicallyAccessedMembers(DataTrimming.Entity)] TRow,
        [DynamicallyAccessedMembers(DataTrimming.Entity)] TOwnerKey,
        [DynamicallyAccessedMembers(DataTrimming.Entity)] TTargetKey>(
        string property, string navigation, Func<TOwner, ReferencesMany<TTarget>> read)
        where TOwner : class
        where TTarget : class, IEntity
        where TRow : ReferenceRow<TTarget>
    {
        ArgumentException.ThrowIfNullOrEmpty(property);
        ArgumentException.ThrowIfNullOrEmpty(navigation);
        ArgumentNullException.ThrowIfNull(read);
        ReferencesManyRelationships.Declare<TOwner, TTarget, TRow, TOwnerKey, TTargetKey>(property, navigation, read);
    }

    /// <summary>
    ///     Records a computed <see cref="References{TTarget}" /> — an expression-bodied getter,
    ///     <c>Pistol =&gt; ModifiedPistol ?? OriginalPistol</c>: <paramref name="property" /> on <typeparamref name="TEntity" />,
    ///     mapped as the stored computed column <c>{property}Id</c> of <typeparamref name="TKey" />, which the database computes
    ///     as <paramref name="value" /> says. Called by generated code.
    /// </summary>
    /// <typeparam name="TEntity">The entity declaring the getter.</typeparam>
    /// <typeparam name="TTarget">The aggregate, or the child of one, referred to.</typeparam>
    /// <typeparam name="TKey">The column's type: the aggregate's key, nullable when the getter is.</typeparam>
    /// <param name="property">The getter's name — <c>Pistol</c>.</param>
    /// <param name="optional">Whether the getter may name no row: <c>References&lt;Pistol&gt;?</c>.</param>
    /// <param name="read">Reads the getter.</param>
    /// <param name="value">The getter's body, as an expression of the row.</param>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static void DeclareComputed<
        [DynamicallyAccessedMembers(DataTrimming.Entity)] TEntity,
        [DynamicallyAccessedMembers(DataTrimming.Entity)] TTarget,
        [DynamicallyAccessedMembers(DataTrimming.Entity)] TKey>(
        string property,
        bool optional,
        Func<TEntity, References<TTarget>?> read,
        System.Linq.Expressions.Expression<Func<TEntity, References<TTarget>?>> value)
        where TEntity : class
        where TTarget : class, IEntity
    {
        ArgumentException.ThrowIfNullOrEmpty(property);
        ArgumentNullException.ThrowIfNull(read);
        ArgumentNullException.ThrowIfNull(value);
        ComputedReferences.Declare<TEntity, TTarget, TKey>(property, optional, read, value);
    }

    /// <summary>
    ///     Records the column default a property's initializer gives — <c>= TankCapacity.Create(10000)</c>, <c>= 12</c> —
    ///     made when the model is built. Called by generated code.
    /// </summary>
    /// <param name="entity">The entity type.</param>
    /// <param name="property">The property's name.</param>
    /// <param name="initializer">The initializer's value, as the property holds it.</param>
    public static void DeclareDefault(Type entity, string property, Func<object?> initializer)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentException.ThrowIfNullOrEmpty(property);
        ArgumentNullException.ThrowIfNull(initializer);
        DeclaredDefaults.GetOrAdd(entity, static _ => new(StringComparer.Ordinal))[property] = new InitializerDefault(initializer, Utc: null);
    }

    /// <summary>
    ///     Records that a property's initializer is the clock — <c>= Clock.Now</c>, or <c>= Clock.Now.UtcDateTime</c> —
    ///     which the column defaults to as the database's own clock in UTC. Called by generated code.
    /// </summary>
    /// <param name="entity">The entity type.</param>
    /// <param name="property">The property's name.</param>
    /// <param name="utcDateTime">Whether it reads <c>Clock.Now.UtcDateTime</c>, a <see cref="DateTime" />.</param>
    public static void DeclareClockDefault(Type entity, string property, bool utcDateTime)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentException.ThrowIfNullOrEmpty(property);
        DeclaredDefaults.GetOrAdd(entity, static _ => new(StringComparer.Ordinal))[property] = new InitializerDefault(null, utcDateTime);
    }

    /// <summary>
    ///     Records how Rask reads and writes the <c>ArchivedAt</c> <paramref name="entity" /> declares — <c>public Moment?
    ///     ArchivedAt { get; }</c> — which <c>Archive()</c> and <c>Restore()</c> stamp. Called by generated code.
    /// </summary>
    /// <param name="entity">The entity type.</param>
    /// <param name="get">Reads its <c>ArchivedAt</c>.</param>
    /// <param name="set">Writes its <c>ArchivedAt</c>, through its backing field (or a private setter).</param>
    public static void DeclareArchivedAt(Type entity, Func<object, Moment?> get, Action<object, Moment?> set)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(get);
        ArgumentNullException.ThrowIfNull(set);
        DeclaredArchivedAt[entity] = new ArchivedAtAccess(get, set);
    }

    /// <summary>
    ///     Records how a new <paramref name="entity" /> starts the stamps it declares — <c>public Moment CreatedAt { get; }</c>
    ///     — at <see cref="StampColumn.Unset" /> rather than null: written through their backing fields, each only when it
    ///     still holds null. Called by generated code; run by <see cref="Entity{TId}" />'s constructor.
    /// </summary>
    /// <param name="entity">The entity type.</param>
    /// <param name="fill">Writes the Unset instant it is handed into each stamp that holds null.</param>
    public static void DeclareUnsetStamps(Type entity, Action<object, Moment> fill)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(fill);
        DeclaredUnsetStamps[entity] = fill;
    }

    /// <summary>Starts the stamps <paramref name="entity" />'s class declares at <see cref="StampColumn.Unset" />, as its build registered them.</summary>
    /// <param name="entity">A new entity, from its base constructor.</param>
    internal static void StartStamps(object entity)
    {
        if (DeclaredUnsetStamps.TryGetValue(entity.GetType(), out var fill))
        {
            fill(entity, StampColumn.Unset);
        }
    }

    /// <summary>
    ///     The bit the generator registers an archivable entity by — one that declares a <see cref="Moment" />
    ///     <c>ArchivedAt</c>. No member of <see cref="TraitSet" />: no marker says it, the property does.
    /// </summary>
    internal const TraitSet Archivable = (TraitSet)1024;

    /// <summary>Whether <paramref name="entity" /> can be archived: it declares a <see cref="Moment" /> <c>ArchivedAt</c>.</summary>
    /// <param name="entity">The entity type.</param>
    internal static bool IsArchivable(Type entity) => Has(entity, Archivable);

    /// <summary>How <paramref name="entity" />'s <c>ArchivedAt</c> is read and written, or null when the build registered none.</summary>
    /// <param name="entity">The entity type.</param>
    internal static ArchivedAtAccess? ArchivedAtOf(Type entity) => DeclaredArchivedAt.GetValueOrDefault(entity);

    /// <summary>
    ///     Records the body of an expression-bodied getter — <c>public bool Counts =&gt; MergedParentId == null;</c> — which
    ///     a query reads as its body: <c>Where(f =&gt; f.Counts)</c> is <c>WHERE merged_parent_id IS NULL</c>. Called by
    ///     generated code, once for the entity and once for its read face.
    /// </summary>
    /// <typeparam name="TEntity">The entity, or the read face, declaring the getter.</typeparam>
    /// <typeparam name="TValue">The getter's type.</typeparam>
    /// <param name="property">The getter's name — <c>Counts</c>.</param>
    /// <param name="body">The getter's body, over the row.</param>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static void DeclareGetter<TEntity, TValue>(string property, Expression<Func<TEntity, TValue>> body)
        where TEntity : class
    {
        ArgumentException.ThrowIfNullOrEmpty(property);
        ArgumentNullException.ThrowIfNull(body);
        QueriedGetters.Declare(typeof(TEntity), property, body);
    }

    /// <summary>Whether <paramref name="entity" /> named <paramref name="trait" />. Nothing is named unless it was.</summary>
    /// <param name="entity">The entity type.</param>
    /// <param name="trait">One trait.</param>
    internal static bool Has(Type entity, TraitSet trait) =>
        DeclaredTraits.TryGetValue(entity, out var traits) && (traits & trait) == trait;

    /// <summary>Whether <paramref name="entity" /> is partitioned by tenant, on its own base or through its root.</summary>
    /// <param name="entity">The entity type.</param>
    internal static bool IsPerTenant(Type entity) =>
        Has(entity, TraitSet.PerTenant) || (ReferencesManyRows.OwnerOf(entity) is { } owner && Has(owner, TraitSet.PerTenant));

    /// <summary>Whether <paramref name="entity" /> can be deleted: it declares a public <c>Delete()</c>.</summary>
    /// <param name="entity">The entity type.</param>
    internal static bool IsDeletable(Type entity) =>
        Has(entity, TraitSet.Deletable);

    /// <summary>The tenant aggregate <c>IBelongsTo&lt;TTenant&gt;</c> names, or null.</summary>
    /// <param name="entity">The entity type.</param>
    internal static Type? TenantOf(Type entity) => DeclaredTenants.GetValueOrDefault(entity);

    /// <summary>The key type of the tenant <c>IBelongsTo&lt;TTenant&gt;</c> names, or null for a tenant kept as a <see cref="Guid" />.</summary>
    /// <param name="entity">The entity type.</param>
    internal static Type? TenantKeyFor(Type entity) => DeclaredTenantKeys.GetValueOrDefault(entity);

    /// <summary>The collections of values <paramref name="entity" /> declared, or none.</summary>
    /// <param name="entity">The entity type.</param>
    internal static IReadOnlyList<ValueCollection> CollectionsFor(Type entity) =>
        DeclaredCollections.TryGetValue(entity, out var collections) ? collections : [];

    /// <summary>The fields behind <paramref name="entity" />'s children that EF Core cannot find by name, or none.</summary>
    /// <param name="entity">The entity type.</param>
    internal static IReadOnlyList<ChildField> ChildFieldsFor(Type entity) =>
        DeclaredChildFields.TryGetValue(entity, out var fields) ? fields : [];

    /// <summary>The column defaults <paramref name="entity" />'s initializers give, by property, or none.</summary>
    /// <param name="entity">The entity type.</param>
    internal static IEnumerable<KeyValuePair<string, InitializerDefault>> DefaultsFor(Type entity) =>
        DeclaredDefaults.TryGetValue(entity, out var defaults) ? defaults : Array.Empty<KeyValuePair<string, InitializerDefault>>();
}
