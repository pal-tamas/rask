using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;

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
///         An entity that registers nothing carries nothing: no timestamps, no version, no soft delete.
///     </para>
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class ConventionRegistry
{
    private static readonly ConcurrentDictionary<Type, TraitSet> DeclaredTraits = new();
    private static readonly ConcurrentDictionary<Type, Type> DeclaredTenantKeys = new();
    private static readonly ConcurrentDictionary<Type, List<ValueCollection>> DeclaredCollections = new();
    private static readonly ConcurrentDictionary<Type, List<ChildField>> DeclaredChildFields = new();
    private static readonly ConcurrentDictionary<Type, Type> DeclaredTenantParents = new();
    private static readonly ConcurrentDictionary<Type, Type> DeclaredTenants = new();
    private static readonly ConcurrentDictionary<Type, Type> DeclaredSharers = new();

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
    ///     Records a <see cref="BelongsTo{TAggregate}" /> property: <paramref name="property" /> on
    ///     <typeparamref name="TEntity" />, mapped as the column <c>{property}Id</c> of <typeparamref name="TKey" /> and the
    ///     relationship to <typeparamref name="TAggregate" />'s key. Called by generated code.
    /// </summary>
    /// <typeparam name="TEntity">The entity declaring the reference.</typeparam>
    /// <typeparam name="TAggregate">The aggregate referred to.</typeparam>
    /// <typeparam name="TKey">The column's type: the aggregate's key, nullable when the reference is optional.</typeparam>
    /// <param name="property">The reference's name — <c>Vehicle</c>.</param>
    /// <param name="optional">Whether the reference may be empty.</param>
    /// <param name="read">Reads the reference.</param>
    /// <param name="write">Writes it, through its setter whatever its access.</param>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static void DeclareBelongsTo<
        [DynamicallyAccessedMembers(DataTrimming.Entity)] TEntity,
        [DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate,
        [DynamicallyAccessedMembers(DataTrimming.Entity)] TKey>(
        string property,
        bool optional,
        Func<TEntity, BelongsTo<TAggregate>?> read,
        Action<TEntity, BelongsTo<TAggregate>?> write)
        where TEntity : class
        where TAggregate : class, IAggregate
    {
        ArgumentException.ThrowIfNullOrEmpty(property);
        ArgumentNullException.ThrowIfNull(read);
        ArgumentNullException.ThrowIfNull(write);
        BelongsToRelationships.Declare<TEntity, TAggregate, TKey>(property, optional, read, write);
    }

    /// <summary>
    ///     Records a <see cref="BelongsToTenant{TAggregate}" /> property: <paramref name="property" /> on the shared
    ///     <typeparamref name="TEntity" />, kept per tenant as the column <c>{property}Id</c> of <typeparamref name="TKey" /> on
    ///     its sharing table. Called by generated code.
    /// </summary>
    /// <typeparam name="TEntity">The shared aggregate declaring the reference.</typeparam>
    /// <typeparam name="TAggregate">The aggregate referred to.</typeparam>
    /// <typeparam name="TKey">The column's type: the aggregate's key, nullable.</typeparam>
    /// <param name="property">The reference's name — <c>Category</c>.</param>
    /// <param name="read">Reads the reference.</param>
    /// <param name="write">Writes it, through its setter whatever its access.</param>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static void DeclareBelongsToTenant<
        [DynamicallyAccessedMembers(DataTrimming.Entity)] TEntity,
        [DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate,
        [DynamicallyAccessedMembers(DataTrimming.Entity)] TKey>(
        string property,
        Func<TEntity, BelongsToTenant<TAggregate>?> read,
        Action<TEntity, BelongsToTenant<TAggregate>?> write)
        where TEntity : class
        where TAggregate : class, IAggregate
    {
        ArgumentException.ThrowIfNullOrEmpty(property);
        ArgumentNullException.ThrowIfNull(read);
        ArgumentNullException.ThrowIfNull(write);
        TenantValues.Declare(new TenantValueDeclaration(
            typeof(TEntity),
            typeof(TAggregate),
            typeof(TKey),
            property,
            entity => read((TEntity)entity)?.Key,
            (entity, key) => write((TEntity)entity, BelongsToTenant.FromKey<TAggregate>(key))));
    }

    /// <summary>
    ///     Records a <see cref="HasMany{TChild}" /> of another aggregate: <paramref name="property" /> on
    ///     <typeparamref name="TParent" />, holding the <typeparamref name="TDependent" />s whose <c>BelongsTo</c> names it —
    ///     queried, never loaded, and deleted with it. Called by generated code.
    /// </summary>
    /// <typeparam name="TParent">The aggregate declaring the <c>HasMany</c>.</typeparam>
    /// <typeparam name="TDependent">The dependent aggregate.</typeparam>
    /// <param name="property">The property's name — <c>Transactions</c>.</param>
    /// <param name="read">Reads the property.</param>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static void DeclareDependents<
        [DynamicallyAccessedMembers(DataTrimming.Entity)] TParent,
        [DynamicallyAccessedMembers(DataTrimming.Entity)] TDependent>(
        string property,
        Func<TParent, HasMany<TDependent>> read)
        where TParent : class, IAggregate
        where TDependent : class, IAggregate
    {
        ArgumentException.ThrowIfNullOrEmpty(property);
        ArgumentNullException.ThrowIfNull(read);
        DeclaredDependents.Declare(new Dependents<TParent, TDependent>(property, read));
    }

    /// <summary>
    ///     Records the aggregate <c>IBelongsToTenantThrough&lt;TParent&gt;</c> names: <paramref name="entity" /> belongs to the
    ///     tenant of the <paramref name="parent" /> it points at. Called by generated code.
    /// </summary>
    /// <param name="entity">The aggregate that keeps no tenant of its own.</param>
    /// <param name="parent">The aggregate whose tenant its rows are.</param>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static void DeclareTenantParent(Type entity, Type parent)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(parent);
        DeclaredTenantParents[entity] = parent;
    }

    /// <summary>
    ///     Records the tenant aggregate <c>ISharedBy&lt;TTenant&gt;</c> names: <paramref name="entity" />'s rows are shared by
    ///     the tenants, each reading the ones it uses. Called by generated code.
    /// </summary>
    /// <param name="entity">The shared aggregate.</param>
    /// <param name="tenant">The tenant aggregate.</param>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static void DeclareSharedBy(Type entity, Type tenant)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(tenant);
        DeclaredSharers[entity] = tenant;
    }

    /// <summary>The tenant aggregate <c>ISharedBy&lt;TTenant&gt;</c> names for <paramref name="entity" />, or null.</summary>
    /// <param name="entity">The entity type.</param>
    internal static Type? SharerOf(Type entity) => DeclaredSharers.GetValueOrDefault(entity);

    /// <summary>Whether <paramref name="entity" /> says <c>ISharedBy&lt;TTenant&gt;</c>.</summary>
    /// <param name="entity">The entity type.</param>
    internal static bool IsShared(Type entity) => !DeclaredSharers.IsEmpty && DeclaredSharers.ContainsKey(entity);

    /// <summary>Whether any aggregate says <c>ISharedBy&lt;TTenant&gt;</c>, so a save has sharing to record.</summary>
    internal static bool AnyShared => !DeclaredSharers.IsEmpty;

    /// <summary>The aggregate <c>IBelongsToTenantThrough&lt;TParent&gt;</c> names for <paramref name="entity" />, or null.</summary>
    /// <param name="entity">The entity type.</param>
    internal static Type? TenantParentOf(Type entity) => DeclaredTenantParents.GetValueOrDefault(entity);

    /// <summary>Whether <paramref name="entity" /> named <paramref name="trait" />. Nothing is named unless it was.</summary>
    /// <param name="entity">The entity type.</param>
    /// <param name="trait">One trait.</param>
    internal static bool Has(Type entity, TraitSet trait) =>
        DeclaredTraits.TryGetValue(entity, out var traits) && (traits & trait) == trait;

    /// <summary>Whether <paramref name="entity" /> is partitioned by tenant, on its own base or through its root.</summary>
    /// <param name="entity">The entity type.</param>
    internal static bool IsPerTenant(Type entity) => Has(entity, TraitSet.PerTenant);

    /// <summary>Whether <paramref name="entity" /> gets a generated delete — <see cref="IDeletable" /> or <see cref="ISoftDeletes" />.</summary>
    /// <param name="entity">The entity type.</param>
    internal static bool IsDeletable(Type entity) =>
        Has(entity, TraitSet.Deletable) || Has(entity, TraitSet.SoftDelete);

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
}
