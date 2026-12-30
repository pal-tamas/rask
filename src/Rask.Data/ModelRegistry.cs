using System.Collections.Concurrent;
using System.ComponentModel;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Rask.Values;

namespace Rask.Data;

/// <summary>
///     The set of entities the model is built from, contributed by each assembly's generated registry.
/// </summary>
/// <remarks>
///     <para>
///         An app writes no <c>DbContext</c> and no <see cref="IEntityTypeConfiguration{TEntity}" />
///         classes: a source generator finds every <see cref="Aggregate{TId}" /> in the compilation and registers
///         a contribution here, which <see cref="RaskDbContext" /> replays in <c>OnModelCreating</c>.
///     </para>
///     <para>
///         Generated code, not reflection. Nothing here scans an assembly or looks a method up by name,
///         so the model survives a trimmed publish — the failure this avoids is an entity the trimmer
///         dropped, which produces a missing table and a green build.
///     </para>
///     <para>
///         Registration is per-assembly and <b>replacing</b>: a group re-registering (a hot reload, a
///         test host loading the same assembly twice) supersedes its previous contribution rather than
///         doubling it.
///     </para>
/// </remarks>
public static class ModelRegistry
{
    private static readonly ConcurrentDictionary<Type, Contribution> Contributions = new();

    // The app's model rules, which its generated code names as it loads — and a test's own, for its flow alone.
    private static readonly AsyncLocal<AppModel?> InFlow = new();
    private static AppModel? _appModel;

    /// <summary>Whether any assembly has contributed entities.</summary>
    /// <remarks>
    ///     <c>false</c> means the app declared no entity, which is why <see cref="RaskDbContext" /> maps
    ///     nothing — the honest answer to "my table is missing" when the entity lives in an assembly the
    ///     generator never ran over.
    /// </remarks>
    public static bool IsEmpty => Contributions.IsEmpty;

    /// <summary>
    ///     Replaces <paramref name="group" />'s contribution to the model. Called by generated code.
    /// </summary>
    /// <param name="group">The generated registry class, standing for its assembly.</param>
    /// <param name="mapEntities">Adds each of the assembly's entities to the model.</param>
    /// <param name="applyConfigurations">
    ///     Runs each entity's own static <c>Configure</c>, for those that declare one.
    /// </param>
    /// <param name="configureConventions">
    ///     Registers the value converters for the assembly's strongly-typed ids, so every property of one
    ///     — key, foreign key, nullable — is converted without being named individually.
    /// </param>
    public static void Replace(
        Type group,
        Action<ModelBuilder> mapEntities,
        Action<ModelBuilder> applyConfigurations,
        Action<ModelConfigurationBuilder> configureConventions)
    {
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(mapEntities);
        ArgumentNullException.ThrowIfNull(applyConfigurations);
        ArgumentNullException.ThrowIfNull(configureConventions);

        Contributions[group] = new Contribution(mapEntities, applyConfigurations, configureConventions);
    }

    /// <summary>
    ///     Names the app's <see cref="IRaskModel" />, whose rules then reach every model built through this registry.
    ///     Called by generated code.
    /// </summary>
    /// <typeparam name="TModel">The app's one model class.</typeparam>
    /// <exception cref="InvalidOperationException">Another assembly already named a different one.</exception>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static void UseModel<TModel>()
        where TModel : IRaskModel =>
        UseModel(typeof(TModel), TModel.Conventions, TModel.Model);

    /// <summary>The app's model rules, as delegates: what <see cref="UseModel{TModel}" /> records.</summary>
    internal static void UseModel(Type type, Action<ModelConfigurationBuilder> conventions, Action<ModelBuilder> model)
    {
        Refuse(_appModel, type);
        _appModel = new AppModel(type, conventions, model);
    }

    /// <summary>
    ///     Names <paramref name="type" />'s rules as the app's for the calling flow — the test that calls it and what it
    ///     awaits — until the scope is disposed, over the ones the process's code named. Test seam: those are every other
    ///     test's too. Not async, so it binds the flow of whatever calls it.
    /// </summary>
    /// <exception cref="InvalidOperationException">The flow already named a different one.</exception>
    internal static IDisposable UseModelInFlow(Type type, Action<ModelConfigurationBuilder> conventions, Action<ModelBuilder> model)
    {
        var previous = InFlow.Value;
        Refuse(previous, type);
        InFlow.Value = new AppModel(type, conventions, model);
        return new FlowModel(previous);
    }

    private static AppModel? Current => InFlow.Value ?? _appModel;

    // Two assemblies loading the same type (a hot reload, a test host) is one model; two different types is two
    // sets of rules for one database, and picking either would quietly change the schema.
    private static void Refuse(AppModel? current, Type type)
    {
        if (current is not null && !string.Equals(current.Type.FullName, type.FullName, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"Both {current.Type.FullName} and {type.FullName} implement IRaskModel. An app has one: move the rules "
                + "of one into the other and delete it.");
        }
    }

    private sealed class FlowModel(AppModel? previous) : IDisposable
    {
        public void Dispose() => InFlow.Value = previous;
    }

    /// <summary>Registers every assembly's strongly-typed id conversions.</summary>
    /// <remarks>
    ///     Separate from <see cref="Apply(Microsoft.EntityFrameworkCore.ModelBuilder)" /> because EF Core asks for conventions before it builds the
    ///     model — a converter registered in <c>OnModelCreating</c> is already too late for the key it was
    ///     meant to convert.
    /// </remarks>
    public static ModelConfigurationBuilder ApplyConventions(ModelConfigurationBuilder configurationBuilder)
    {
        ArgumentNullException.ThrowIfNull(configurationBuilder);

        // Rask's names — delivery_notes, shelf_id, ix_parcels_shelf_id — which the app's TableNames, ColumnNames and
        // ConstraintNames below may replace.
        StoreNameConvention.Defaults(configurationBuilder);

        // A BelongsTo's index or rule written after ApplyRaskConventions moves onto its column; one never mapped is refused.
        configurationBuilder.Conventions.Add(static _ => new BelongsToConvention());

        AddValueColumns(configurationBuilder);
        // A `{ get; }` auto-property of an entity is a column, written through the compiler's backing field.
        configurationBuilder.Conventions.Add(static services => new GetOnlyPropertyConvention(services.GetService<ITypeMappingSource>()));

        // An index's Covering(…) becomes the provider's own included columns as the model is finalized.
        configurationBuilder.Conventions.Add(static services =>
            new CoveringIndexConvention(services.GetService<IDatabaseProvider>()?.Name));

        // x.Loosely() is the provider's case- and accent-insensitive collation, in the query that asks for it.
        configurationBuilder.Conventions.Add(static services => SearchTextConvention.For(services));

        // A JSON column on SQL Server stays nvarchar(max) at every compatibility level.
        configurationBuilder.Conventions.Add(static services =>
            new JsonContainerTextConvention(services.GetService<IDatabaseProvider>()?.Name));

        // A typed id over a Guid is written lower case wherever its column is text.
        configurationBuilder.Conventions.Add(static services =>
            new GuidIdTextConvention(services.GetService<IRelationalTypeMappingSource>()));

        // On SQL Server every uniqueidentifier is stored so it sorts as .NET, PostgreSQL and SQLite sort it: by time.
        // After the text convention above, which takes the columns that are text out of its way. The mark tells
        // UseRaskSqlServer's own copy, which holds every other model to it, to leave this one to this convention.
        configurationBuilder.Conventions.Add(static _ => new RaskConventionsMark());
        configurationBuilder.Conventions.Add(static services => SqlServerGuidOrderConvention.For(services, OneValueConverters.ThenStoredGuid));

        AddSqlConventions(configurationBuilder);

        // A b.Prune(…) reaches the built model as a runtime annotation, and no migration's snapshot.
        configurationBuilder.Conventions.Add(static _ => new PruneConvention());

        // A table that belongs to the app's tenant refers to its key, so a tenant with rows is not deleted.
        configurationBuilder.Conventions.Add(static _ => new TenantReferenceConvention());

        foreach (var contribution in Contributions.Values)
        {
            contribution.ConfigureConventions(configurationBuilder);
        }

        // The app's own rules last, so they can say otherwise about anything above.
        Current?.Conventions(configurationBuilder);

        AddClosingConventions(configurationBuilder);
        return configurationBuilder;
    }

    /// <summary>The conventions that see what every other convention and the app's own rules made.</summary>
    private static void AddClosingConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // A tenant's aggregate with no index led by its tenant gets one — after every other convention and the app's own,
        // so an index any of them adds is seen, and before the constraints are named, so the app's rule names it too.
        configurationBuilder.Conventions.Add(static _ => new TenantIndexConvention());

        // The constraints after every other convention, so an index one of them adds as the model is finalized is named too.
        StoreNameConvention.For(configurationBuilder).NameConstraints(configurationBuilder);

        // Last, once every table and column has its final name: what the last migration's snapshot has and the model no
        // longer maps is kept, nullable, for one migration (expand), and dropped by the next (contract).
        configurationBuilder.Conventions.Add(static services => RetiredColumns.For(services));
    }

    /// <summary>The columns of Rask's own values: a version, money, a code.</summary>
    private static void AddValueColumns(ModelConfigurationBuilder configurationBuilder)
    {
        // Every RowVersion is the int its column holds — an aggregate's Version in a context that maps it on its own too.
        configurationBuilder.Properties<RowVersion>().HaveConversion<RowVersionConverter>();
        MoneyColumnsConvention.Add(configurationBuilder); // currency char(3), country char(2), money decimal(28, 9)
        CodeColumnsConvention.Add(configurationBuilder); // a code declared in code: its stored value, package_type_id for an id
    }

    /// <summary>The conventions that write the model's SQL in the provider's own dialect.</summary>
    private static void AddSqlConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // Computed(…), Default(…) and an index's Where(…) become the provider's own SQL there too.
        configurationBuilder.Conventions.Add(static services => new ComputedColumnConvention(ModelSql.For(services)));
        configurationBuilder.Conventions.Add(static services => new DatabaseDefaultConvention(ModelSql.For(services)));
        configurationBuilder.Conventions.Add(static services => new FilteredIndexConvention(ModelSql.For(services)));
        configurationBuilder.Conventions.Add(static services => new NoOverlapConvention(ModelSql.For(services)));
        configurationBuilder.Conventions.Add(static services => new SequenceConvention(ModelSql.For(services)));

        // A HasData seed that names no Version starts its row at the first version (DEFAULT 1), as a new row does.
        configurationBuilder.Conventions.Add(static _ => new SeedVersionConvention());
    }

    /// <summary>
    ///     Builds the model: every entity is mapped, then Rask's conventions are applied, then the app's
    ///     <see cref="IRaskModel" />, then each entity's own <c>Configure</c> runs.
    /// </summary>
    /// <remarks>
    ///     The order is the point. Conventions land on entities that exist, and an entity's own
    ///     <c>Configure</c> runs <b>last</b> so it can overrule a convention — replace a query
    ///     filter, drop the concurrency token — rather than being quietly overwritten by one.
    ///     The one thing that follows it is the tenant prefix on the indexes <c>Configure</c> declared.
    /// </remarks>
    public static ModelBuilder Apply(ModelBuilder modelBuilder) => Apply(modelBuilder, context: null);

    /// <summary>
    ///     Builds the model, giving the conventions the context they need for the tenant filter.
    /// </summary>
    /// <param name="modelBuilder">The model builder.</param>
    /// <param name="context">The context being built, or null when nothing is tenant-scoped.</param>
    /// <returns>The same model builder.</returns>
    public static ModelBuilder Apply(ModelBuilder modelBuilder, DbContext? context)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        BelongsToLinks.Share(modelBuilder);
        foreach (var contribution in Contributions.Values)
        {
            contribution.MapEntities(modelBuilder);
        }

        if (context is null)
        {
            modelBuilder.ApplyRaskConventions();
        }
        else
        {
            modelBuilder.ApplyRaskConventions(context);
        }

        // The app-wide rules before any entity's own, which is the one thing that comes after them.
        Current?.Model(modelBuilder);

        foreach (var contribution in Contributions.Values)
        {
            contribution.ApplyConfigurations(modelBuilder);
        }

        // A child partitioned through its parent is settled once more: Configure may have given it a TenantId, or
        // moved the key its filter asks by.
        ModelBuilderExtensions.SettleTenancyThroughParents(modelBuilder, context);

        // The app's user of a tenant is filtered once more: AddRaskAuth may have mapped it after the conventions ran.
        ModelBuilderExtensions.FilterAccounts(modelBuilder, context);

        // A child's InForceWhile(…), declared in its own Configure, becomes the index on its aggregate's rows.
        InForceIndexes.Apply(modelBuilder);

        // Each Unique property's index, over its tenant, parent and references, which are all in the model by now.
        UniqueIndexes.Apply(modelBuilder);

        return modelBuilder;
    }

    private sealed record AppModel(
        Type Type,
        Action<ModelConfigurationBuilder> Conventions,
        Action<ModelBuilder> Model);

    private sealed record Contribution(
        Action<ModelBuilder> MapEntities,
        Action<ModelBuilder> ApplyConfigurations,
        Action<ModelConfigurationBuilder> ConfigureConventions);
}
