using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Metadata.Conventions;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;

namespace Rask.Data;

/// <summary>
///     Expand/contract by itself: a column — or a whole table — the model no longer maps is kept for one migration, still
///     readable by the release before and marked retired in the snapshot, and dropped by the next one. The release that stops
///     writing it never drops what the release before it still writes and reads, so a blue-green deploy keeps both running.
/// </summary>
/// <remarks>
///     <para>
///         The convention reads the context's latest migration snapshot. A column the snapshot has, that nothing of the
///         model maps any more, and that the snapshot does not mark retired, is put back as a shadow property marked
///         <see cref="Retirement.Annotation" />, so the next migration keeps it and its snapshot records the retirement. A
///         column the snapshot marks retired is left out: the migration after drops it, and the release running on that
///         snapshot never reads it. A table no entity maps any more is kept the same way, as a property bag of its columns.
///     </para>
///     <para>
///         <b>A <c>NOT NULL</c> column stays <c>NOT NULL</c>, and gets a default</b> (<see cref="RetiredDefaults" />). The new
///         release's inserts leave it out, and the release before, which maps it as never NULL, reads those rows while both
///         run: a NULL there throws in every query that touches one. The default gives it a value it can read, and the
///         constraint, kept, is what proves there is no row without one. Relaxed too, the column would gain nothing — an
///         insert that leaves it out takes the default either way — and SQL Server would rewrite its definition, which it
///         refuses under a filtered index or a computed column. Only a column no value is safe in is relaxed to <c>NULL</c>,
///         and the migration says so (<see cref="RetiredMigrations" />). A retired table is kept exactly as it was, its
///         indexes too: only the release before writes it. Its foreign keys go, or they would refuse the new release's deletes.
///     </para>
///     <para>
///         The annotation holds the path of the member that mapped the column, so a member that only moved to a new
///         column — a rename — is copied over by the migration that adds the new one (<see cref="RetiredMigrations" />).
///         Two migrations that expand and contract the same column in one run are refused when they are applied
///         (<see cref="RetiredMigrations" />).
///     </para>
/// </remarks>
/// <param name="snapshot">The context's latest migration snapshot, or null when it has none.</param>
/// <param name="sql">The provider's dialect, or null for a provider that writes no SQL.</param>
internal sealed class RetiredColumns(Func<IModel?> snapshot, ModelSql? sql) : IModelFinalizingConvention
{
    /// <summary>The name a retired table's property bag is given: this prefix and the table.</summary>
    internal const string TablePrefix = "Rask:Retired:";

    private const string ShadowPrefix = "__Retired_";
    private const string OldJobsNamespace = "Rask.Background.";

    // What says how a column is stored besides its type: its default, its computed SQL, its collation.
    private static readonly HashSet<string> StoreFacets = new(StringComparer.Ordinal)
    {
        RelationalAnnotationNames.DefaultValue,
        RelationalAnnotationNames.DefaultValueSql,
        RelationalAnnotationNames.DefaultConstraintName,
        RelationalAnnotationNames.ComputedColumnSql,
        RelationalAnnotationNames.IsStored,
        RelationalAnnotationNames.Collation,
        RelationalAnnotationNames.Comment,
        RelationalAnnotationNames.Filter,
    };

    /// <summary>The convention for the context <paramref name="services" /> belong to.</summary>
    /// <param name="services">EF Core's internal service provider, as a convention is handed it.</param>
    internal static RetiredColumns For(IServiceProvider services) => new(() => SnapshotInFlow.Value ?? SnapshotOf(services), ModelSql.For(services));

    /// <summary>The snapshot the models built in the calling flow are retired against, over their migrations'. Test seam.</summary>
    internal static AsyncLocal<IModel?> SnapshotInFlow { get; } = new();

    public void ProcessModelFinalizing(IConventionModelBuilder modelBuilder, IConventionContext<IConventionModelBuilder> context)
    {
        foreach (var entityType in modelBuilder.Metadata.GetEntityTypes())
        {
            NameWhatReads(entityType);
        }

        if (snapshot() is not { } previous)
        {
            return;
        }

        foreach (var table in previous.GetEntityTypes()
                     .Where(static e => e.GetTableName() is not null && !e.IsMappedToJson() && !e.IsTableExcludedFromMigrations())
                     .GroupBy(static e => (e.GetTableName()!, e.GetSchema())))
        {
            var (name, schema) = table.Key;
            var store = StoreObjectIdentifier.Table(name, schema);
            var mapped = modelBuilder.Metadata.GetEntityTypes()
                .Where(e => string.Equals(e.GetTableName(), name, StringComparison.Ordinal) && string.Equals(e.GetSchema(), schema, StringComparison.Ordinal))
                .ToList();
            // A table renamed is the same table: the entity that mapped it maps the new one (Rask.Background moved to Rask.Jobs).
            var now = store;
            if (mapped.Count == 0 &&
                table.Select(static e => Moved(e.Name)).Select(n => modelBuilder.Metadata.FindEntityType(n)).FirstOrDefault(static e => e?.GetTableName() is not null) is { } renamed)
            {
                now = StoreObjectIdentifier.Table(renamed.GetTableName()!, renamed.GetSchema());
                mapped = [renamed];
            }

            if (mapped.Count == 0)
            {
                RetireTable(modelBuilder, [.. table.Cast<IReadOnlyEntityType>()], store);
                continue;
            }

            // Case aside: a column only renamed in case (Type → type) is renamed, not kept beside its new spelling, which
            // SQLite and SQL Server would take for the same column.
            var columns = mapped.SelectMany(e => RetiredColumn.Of(e, now)).Select(static c => c.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var owner = mapped.Find(static e => e.BaseType is null) ?? mapped[0];
            foreach (var column in table.SelectMany(e => RetiredColumn.Of(e, store, sql?.JsonColumnType)))
            {
                var leaves = column.Property is not { } was || !(Retirement.IsRetired(was) || was.IsPrimaryKey());
                if (leaves && columns.Add(column.Name))
                {
                    Retire(owner, column);
                }
            }
        }
    }

    // An entity name of Rask's old jobs namespace, under the namespace it moved to (2026-12-03), as the differ pairs them.
    private static string Moved(string entity) =>
        entity.StartsWith(OldJobsNamespace, StringComparison.Ordinal) ? "Rask.Jobs." + entity[OldJobsNamespace.Length..] : entity;

    // The column as a shadow property of the type that maps its table now, of the store type it had: with a default the
    // release before can read, or nullable where no value is safe.
    private void Retire(IConventionEntityType owner, RetiredColumn column)
    {
        // Its own name while nothing of the type has it — a member ignored, or now mapped to another column, has.
        var name = column.Property is { DeclaringType: IReadOnlyEntityType } was && IsFree(owner, was.Name) ? was.Name : ShadowPrefix + column.Name;
        var stated = StatesDefault(column);
        var readable = column.IsNullable || column.IsFilledByTheDatabase || stated;
        var standsIn = readable || sql is null ? null : new RetiredDefaults(sql).For(column);
        var nullable = column.IsNullable || (!readable && standsIn is null);
        if (owner.Builder.Property(nullable ? AsNullable(column.ClrType) : column.ClrType, name, setTypeConfigurationSource: true, fromDataAnnotation: true) is not { } retired)
        {
            return;
        }

        Shape(retired, column, nullable);
        if (standsIn is not null)
        {
            retired.Metadata.SetDefaultValueSql(standsIn, fromDataAnnotation: true);
        }

        if (standsIn is not null || stated)
        {
            // The database's to fill: a seed of the model's names no such column, and is refused without this.
            retired.ValueGenerated(ValueGenerated.OnAdd, fromDataAnnotation: true);
        }

        if (!nullable && column.ClrType == typeof(bool))
        {
            // Nothing writes it through the model: said, or EF Core warns that false and "not set" are one.
            retired.HasSentinel(false, fromDataAnnotation: true);
        }
    }

    private static bool IsFree(IConventionEntityType owner, string name) =>
        owner.FindProperty(name) is null && owner.FindNavigation(name) is null && owner.FindSkipNavigation(name) is null &&
        owner.FindComplexProperty(name) is null && owner.FindIgnoredConfigurationSource(name) is null;

    private static bool StatesDefault(RetiredColumn column) =>
        column.Property is { } property && (property.GetDefaultValueSql() is not null || property.TryGetDefaultValue(out _));

    // A table no entity maps any more: a property bag of its columns, as they were, so the migration keeps it whole — only the
    // release before writes and reads it — and the next drops it.
    private void RetireTable(IConventionModelBuilder modelBuilder, List<IReadOnlyEntityType> types, StoreObjectIdentifier store)
    {
        if (types.Exists(Retirement.IsRetired) ||
            modelBuilder.SharedTypeEntity(TablePrefix + store.DisplayName(), typeof(Dictionary<string, object>), fromDataAnnotation: true) is not { } bag)
        {
            return;
        }

        bag.ToTable(store.Name, store.Schema, fromDataAnnotation: true);
        bag.HasAnnotation(Retirement.Annotation, types[0].Name, fromDataAnnotation: true);
        foreach (var column in types.SelectMany(t => RetiredColumn.Of(t, store, sql?.JsonColumnType)).DistinctBy(static c => c.Name, StringComparer.Ordinal))
        {
            if (bag.IndexerProperty(column.IsNullable ? AsNullable(column.ClrType) : column.ClrType, column.Name, fromDataAnnotation: true) is { } property)
            {
                Shape(property, column, column.IsNullable);
            }
        }

        KeepKeys(bag, types, store);
        KeepIndexes(modelBuilder, bag, types, store);
    }

    // The table's keys as they were, by their names too: a key of another name is dropped and made again, the whole table with it.
    private static void KeepKeys(IConventionEntityTypeBuilder bag, List<IReadOnlyEntityType> types, StoreObjectIdentifier store)
    {
        foreach (var key in types.SelectMany(static t => t.GetDeclaredKeys()))
        {
            var columns = key.Properties.Select(p => p.GetColumnName(store) is { } column ? bag.Metadata.FindProperty(column) : null).OfType<IConventionProperty>().ToList();
            if (columns.Count != key.Properties.Count || (key.IsPrimaryKey() && bag.Metadata.FindPrimaryKey() is not null))
            {
                continue;
            }

            var kept = key.IsPrimaryKey() ? bag.PrimaryKey(columns, fromDataAnnotation: true) : bag.HasKey(columns, fromDataAnnotation: true);
            kept?.HasName(key.GetName(store), fromDataAnnotation: true);
        }
    }

    // The table's indexes as they were: the release before still looks its rows up by them, and its unique ones still
    // refuse what it writes twice. One whose name the model gives another index now is left to it.
    private static void KeepIndexes(IConventionModelBuilder modelBuilder, IConventionEntityTypeBuilder bag, List<IReadOnlyEntityType> types, StoreObjectIdentifier store)
    {
        var taken = modelBuilder.Metadata.GetEntityTypes().Where(e => !ReferenceEquals(e, bag.Metadata))
            .SelectMany(static e => e.GetDeclaredIndexes()).Select(static i => i.GetDatabaseName()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var index in types.SelectMany(static t => t.GetDeclaredIndexes()))
        {
            var columns = IndexProperties.Scalars<IReadOnlyProperty>(index.Properties)?.Select(m => m.GetColumnName(store)).OfType<string>().ToList();
            if (columns is null || columns.Count != index.Properties.Count ||
                index.GetDatabaseName(store) is not { } name || taken.Contains(name) ||
                bag.HasIndex(columns, name, fromDataAnnotation: true) is not { } kept)
            {
                continue;
            }

            kept.IsUnique(index.IsUnique, fromDataAnnotation: true);
            kept.IsDescending(index.IsDescending, fromDataAnnotation: true);
            foreach (var facet in index.GetAnnotations().Where(IsStoreFacet))
            {
                // An index's included columns are named by their members, which the bag names by their columns.
                var value = facet.Value is IReadOnlyList<string> included && facet.Name.EndsWith("Include", StringComparison.Ordinal)
                    ? included.Select(m => index.DeclaringEntityType.FindProperty(m)?.GetColumnName(store) ?? m).ToArray()
                    : facet.Value;
                kept.HasAnnotation(facet.Name, value, fromDataAnnotation: true);
            }
        }
    }

    // The store shape the snapshot says the column had, under its own name.
    private static void Shape(IConventionPropertyBuilder property, RetiredColumn column, bool nullable)
    {
        property.HasColumnName(column.Name, fromDataAnnotation: true);
        property.IsRequired(!nullable, fromDataAnnotation: true);
        property.ValueGenerated(ValueGenerated.Never, fromDataAnnotation: true);
        if (column.StoreType is { } type)
        {
            property.HasColumnType(type, fromDataAnnotation: true);
        }

        property.HasAnnotation(Retirement.Annotation, column.Path, fromDataAnnotation: true);
        if (column.Property is not { } was)
        {
            return;
        }

        property.HasMaxLength(was.GetMaxLength(), fromDataAnnotation: true);
        property.HasPrecision(was.GetPrecision(), fromDataAnnotation: true);
        property.HasScale(was.GetScale(), fromDataAnnotation: true);
        property.IsUnicode(was.IsUnicode(), fromDataAnnotation: true);
        property.IsFixedLength(was.IsFixedLength(), fromDataAnnotation: true);
        foreach (var facet in was.GetAnnotations().Where(IsStoreFacet))
        {
            property.HasAnnotation(facet.Name, facet.Value, fromDataAnnotation: true);
        }

        if (column.IsFilledByTheDatabase || was.IsPrimaryKey())
        {
            property.ValueGenerated(was.ValueGenerated, fromDataAnnotation: true);
            property.IsConcurrencyToken(column.IsRowVersion, fromDataAnnotation: true);
        }
    }

    // An annotation that is part of how the database holds a column or an index: EF Core's own, and the provider's.
    private static bool IsStoreFacet(IAnnotation annotation) =>
        StoreFacets.Contains(annotation.Name) ||
        annotation.Name.StartsWith("SqlServer:", StringComparison.Ordinal) ||
        annotation.Name.StartsWith("Npgsql:", StringComparison.Ordinal) ||
        annotation.Name.StartsWith("Sqlite:", StringComparison.Ordinal);

    // An enum stored as text says one of its names in the snapshot, which knows the column as a string: what the column
    // starts at once it leaves the model (RetiredDefaults).
    private static void NameWhatReads(IConventionTypeBase type)
    {
        foreach (var property in type.GetDeclaredProperties())
        {
            var held = Nullable.GetUnderlyingType(property.ClrType) ?? property.ClrType;
            if (held.IsEnum && (property.GetValueConverter()?.ProviderClrType ?? property.GetProviderClrType()) == typeof(string) &&
                Enum.GetNames(held) is [var first, ..])
            {
                var value = Enum.Parse(held, first);
                property.Builder.HasAnnotation(
                    Retirement.Reads, property.GetValueConverter() is { } converter ? converter.ConvertToProvider(value) : value.ToString(), fromDataAnnotation: true);
            }
        }

        foreach (var complex in type.GetDeclaredComplexProperties())
        {
            NameWhatReads(complex.ComplexType);
        }
    }

    private static Type AsNullable(Type type) =>
        type.IsValueType && Nullable.GetUnderlyingType(type) is null ? typeof(Nullable<>).MakeGenericType(type) : type;

    // The latest snapshot of the context's migrations: none for a context without them, or where the migrations cannot be
    // reached from the convention's services.
    private static IModel? SnapshotOf(IServiceProvider services)
    {
        try
        {
            return services.GetService<IMigrationsAssembly>()?.ModelSnapshot?.Model;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }
}
