using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Metadata.Conventions;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;

namespace Rask.Data;

/// <summary>
///     Expand/contract by itself: a column — or a whole table — the model no longer maps is kept for one migration, made
///     nullable and marked retired in the snapshot, and dropped by the next one. The release that stops writing it never
///     drops what the release before it still writes, so a blue-green deploy keeps both running.
/// </summary>
/// <remarks>
///     <para>
///         The convention reads the context's latest migration snapshot. A column the snapshot has, that no property of
///         the model maps any more, and that the snapshot does not mark retired, is put back as a nullable shadow property
///         marked <see cref="Annotation" /> — so the next migration only relaxes it to <c>NULL</c> (the old release's
///         inserts still fill it, the new release's leave it empty) and its snapshot records the retirement. A column the
///         snapshot marks retired is left out: the migration after drops it, and the release running on that snapshot
///         never reads it. A table no entity maps any more is kept the same way, as a property bag of its columns.
///     </para>
///     <para>
///         The annotation holds the name of the property that mapped the column, so a property that only moved to a new
///         column — a rename — is copied over by the migration that adds the new one (<see cref="RetiredMigrations" />).
///         Two migrations that expand and contract the same column in one run are refused when they are applied
///         (<see cref="RetiredMigrations" />).
///     </para>
/// </remarks>
/// <param name="snapshot">The context's latest migration snapshot, or null when it has none.</param>
internal sealed class RetiredColumns(Func<IModel?> snapshot) : IModelFinalizingConvention
{
    /// <summary>On a retired column's property (or a retired table's entity type): the property (or entity) that mapped it.</summary>
    internal const string Annotation = "Rask:Retired";

    /// <summary>The name a retired table's property bag is given: this prefix and the table.</summary>
    internal const string TablePrefix = "Rask:Retired:";

    private const string ShadowPrefix = "__Retired_";
    private const string OldJobsNamespace = "Rask.Background.";

    /// <summary>The convention for the context <paramref name="services" /> belong to.</summary>
    /// <param name="services">EF Core's internal service provider, as a convention is handed it.</param>
    internal static RetiredColumns For(IServiceProvider services) => new(() => SnapshotInFlow.Value ?? SnapshotOf(services));

    /// <summary>The snapshot the models built in the calling flow are retired against, over their migrations'. Test seam.</summary>
    internal static AsyncLocal<IModel?> SnapshotInFlow { get; } = new();

    /// <summary>Whether <paramref name="property" /> maps a retired column.</summary>
    internal static bool IsRetired(IReadOnlyAnnotatable property) => property.FindAnnotation(Annotation) is not null;

    public void ProcessModelFinalizing(IConventionModelBuilder modelBuilder, IConventionContext<IConventionModelBuilder> context)
    {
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
            var columns = mapped.SelectMany(e => Columns(e, now)).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var owner = mapped.Find(static e => e.BaseType is null) ?? mapped[0];
            foreach (var (property, column) in table.SelectMany(e => Columns(e, store).Select(c => (Property: Find(e, c, store), Column: c))))
            {
                if (property is null || columns.Contains(column) || IsRetired(property) || property.IsPrimaryKey())
                {
                    continue;
                }

                Retire(owner, property, column, store);
                columns.Add(column);
            }
        }
    }

    // An entity name of Rask's old jobs namespace, under the namespace it moved to (2026-12-03), as the differ pairs them.
    private static string Moved(string entity) =>
        entity.StartsWith(OldJobsNamespace, StringComparison.Ordinal) ? "Rask.Jobs." + entity[OldJobsNamespace.Length..] : entity;

    // The model's (or the snapshot's) columns of a type in a table: its properties' and, through complex properties, theirs —
    // a JSON one as its one container column.
    private static IEnumerable<string> Columns(IReadOnlyTypeBase type, StoreObjectIdentifier store)
    {
        foreach (var property in type.GetProperties())
        {
            if (property.GetColumnName(store) is { } column)
            {
                yield return column;
            }
        }

        foreach (var complex in type.GetComplexProperties().Select(static c => c.ComplexType))
        {
            if (complex.GetContainerColumnName() is { } container)
            {
                yield return container;
                continue;
            }

            foreach (var column in Columns(complex, store))
            {
                yield return column;
            }
        }
    }

    // The plain property of a snapshot type that maps the column; a complex property's column is not put back.
    private static IReadOnlyProperty? Find(IReadOnlyEntityType type, string column, StoreObjectIdentifier store) =>
        type.GetProperties().FirstOrDefault(p => string.Equals(p.GetColumnName(store), column, StringComparison.Ordinal));

    // The column as a nullable shadow property of the type that maps its table now, of the store type it had.
    private static void Retire(IConventionEntityType owner, IReadOnlyProperty was, string column, StoreObjectIdentifier store)
    {
        // Its own name while nothing of the type has it — a member ignored, or now mapped to another column, has.
        var name = owner.FindProperty(was.Name) is null && owner.FindNavigation(was.Name) is null &&
                   owner.FindSkipNavigation(was.Name) is null && owner.FindComplexProperty(was.Name) is null &&
                   owner.FindIgnoredConfigurationSource(was.Name) is null
            ? was.Name
            : ShadowPrefix + column;
        if (owner.Builder.Property(AsNullable(was.ClrType), name, setTypeConfigurationSource: true, fromDataAnnotation: true) is not { } retired)
        {
            return;
        }

        Shape(retired, was, column, store);
    }

    // A table no entity maps any more: a property bag of its columns, nullable but for its key, so the migration relaxes and
    // keeps it, and the next drops it.
    private static void RetireTable(IConventionModelBuilder modelBuilder, List<IReadOnlyEntityType> types, StoreObjectIdentifier store)
    {
        if (types.Exists(IsRetired) ||
            modelBuilder.SharedTypeEntity(TablePrefix + store.DisplayName(), typeof(Dictionary<string, object>), fromDataAnnotation: true) is not { } bag)
        {
            return;
        }

        bag.ToTable(store.Name, store.Schema, fromDataAnnotation: true);
        bag.HasAnnotation(Annotation, types[0].Name, fromDataAnnotation: true);
        var keyed = new List<string>();
        foreach (var (was, column) in types.SelectMany(static t => t.GetProperties())
                     .Select(p => (Property: p, Column: p.GetColumnName(store)))
                     .Where(static c => c.Column is not null)
                     .DistinctBy(static c => c.Column, StringComparer.Ordinal))
        {
            var key = was.IsPrimaryKey();
            if (bag.IndexerProperty(key ? was.ClrType : AsNullable(was.ClrType), column!, fromDataAnnotation: true) is not { } property)
            {
                continue;
            }

            Shape(property, was, column!, store, nullable: !key);
            if (key)
            {
                property.ValueGenerated(ValueGenerated.Never, fromDataAnnotation: true);
                keyed.Add(column!);
            }
        }

        if (keyed.Count > 0)
        {
            bag.PrimaryKey(keyed, fromDataAnnotation: true);
        }
    }

    // The store shape the snapshot says the column had, under its own name, nullable unless it is a key's.
    private static void Shape(IConventionPropertyBuilder property, IReadOnlyProperty was, string column, StoreObjectIdentifier store, bool nullable = true)
    {
        property.HasColumnName(column, fromDataAnnotation: true);
        property.IsRequired(!nullable, fromDataAnnotation: true);
        if (was.GetColumnType(store) is { } type)
        {
            property.HasColumnType(type, fromDataAnnotation: true);
        }

        property.HasMaxLength(was.GetMaxLength(), fromDataAnnotation: true);
        property.HasPrecision(was.GetPrecision(), fromDataAnnotation: true);
        property.HasScale(was.GetScale(), fromDataAnnotation: true);
        property.IsUnicode(was.IsUnicode(), fromDataAnnotation: true);
        property.IsFixedLength(was.IsFixedLength(), fromDataAnnotation: true);
        property.HasAnnotation(Annotation, was.Name, fromDataAnnotation: true);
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
