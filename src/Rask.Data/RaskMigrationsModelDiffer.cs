using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Internal;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.EntityFrameworkCore.Update;
using Microsoft.EntityFrameworkCore.Update.Internal;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Rask.Data;

// MigrationsModelDiffer and its dependencies are EF Core's "internal" API, and the only place that decides the default
// of a column a migration turns NOT NULL. ValueCollectionNullabilityTests pin the result on every provider, so an EF
// Core upgrade that moves it goes red instead of writing "{}" again.
#pragma warning disable EF1001

/// <summary>
///     EF Core's migration differ, with an empty ARRAY — not an object — as the default of a JSON collection column that
///     a migration adds or turns <c>NOT NULL</c>, the foreign keys from a tenant's tables to the tenant
///     (<c>IBelongsTo&lt;Tenant&gt;</c>), and a constraint renamed rather than dropped and added
///     (<see cref="ConstraintRenames" />), and a column or table the model stopped mapping kept readable for one migration and
///     dropped by the next — a retired soft delete's <c>DeletedAt</c> copied into the <c>ArchivedAt</c> that replaces it
///     (<c>RetiredColumns</c>, <see cref="RetiredMigrations" />).
/// </summary>
/// <remarks>
///     <para>
///     EF Core gives every JSON column that becomes <c>NOT NULL</c> the default <c>"{}"</c>, which every provider then
///     writes into the rows that are there: right for one value object, but a collection of them can read none of those
///     rows back. <c>"[]"</c> is what an empty collection is stored as, so the generated migration fills them with that.
///     A JSON column holding ONE value object keeps <c>"{}"</c>.
///     </para>
///     <para>
///         The <c>Version</c> an aggregate's table gains — every aggregate has one — starts its rows at 1, as a new row does.
///     </para>
///     <para>
///         A <see cref="TenantReference" /> is no foreign key of the model, so EF Core's differ never sees it: it is added
///         here from the annotations of the two models — inside the <c>CREATE TABLE</c> on SQLite, which makes a foreign
///         key only with its table, and after every other operation elsewhere, once the tenant's table is there too.
///     </para>
///     <para>
///         A column of moments the target stores as UTC and the source kept as the wall clock gets its rewrite step
///         (<see cref="MomentsInUtc" />), after every other operation — so a table or column the same migration renames
///         (Rask's names over an older database) is found under its old name and rewritten under its new one.
///     </para>
///     <para>
///         A SQLite column the target keeps its Guids in as lower-case text and the source did not is lowered once
///         (<see cref="GuidsInLowerCase" />), before the seed data.
///     </para>
///     <para>
///         A child's tenant column the target has and the source did not is filled from its parent's
///         (<see cref="ChildTenantFill" />), parents first, before the seed data.
///     </para>
///     <para>
///         A table a battery marks with <see cref="StoreKeyRebuild" /> whose key turns from a store-numbered integer into
///         a Guid is rebuilt rather than altered (<see cref="StoreKeyRebuildOperations" />).
///     </para>
///     <para>
///         An <c>AlterColumn</c> that turns an app's integer column — a key, or a column holding one of its numbers — into a
///         Guid is marked to be moved in place, each number <c>n</c> carried as <c>TenantNumber.ToGuid(n)</c>
///         (<see cref="NumbersToGuids" />).
///     </para>
///     <para>
///         A <c>b.Numbered(…)</c> numbering new to a table already there, or whose rules changed, numbers the table's rows
///         once (<see cref="NumberedMigration" />), after every other operation.
///     </para>
///     <para>
///         A foreign key or an index Rask's own conventions add to a table already there is marked to be added only when
///         the database does not have it yet (<see cref="IfMissing" />): a snapshot that lost one the database kept no
///         longer stops the migration on its name.
///     </para>
/// </remarks>
internal sealed class RaskMigrationsModelDiffer(
    IRelationalTypeMappingSource typeMappingSource,
    IMigrationsAnnotationProvider migrationsAnnotationProvider,
    IRelationalAnnotationProvider relationalAnnotationProvider,
    IRowIdentityMapFactory rowIdentityMapFactory,
    CommandBatchPreparerDependencies commandBatchPreparerDependencies,
    IDatabaseProvider databaseProvider,
    ISqlGenerationHelper sqlGenerationHelper)
    : MigrationsModelDiffer(
        typeMappingSource,
        migrationsAnnotationProvider,
        relationalAnnotationProvider,
        rowIdentityMapFactory,
        commandBatchPreparerDependencies)
{
    private const string EmptyObject = "{}";
    private const string EmptyArray = "[]";
    private const int FirstVersion = 1;
    private const string VersionColumn = "Version";
    private const string RegisteredKey = "Rask:MigrationsModelDiffer";
    private const string OldJobsNamespace = "Rask.Background.";
    private const string NewJobsNamespace = "Rask.Jobs.";

    /// <summary>
    ///     Registers this differ in a context's internal services, from the <c>ApplyServices</c> of an options extension
    ///     the context already carries.
    /// </summary>
    /// <param name="services">EF Core's internal service collection.</param>
    /// <remarks>
    ///     Not <c>ReplaceService</c>: that changes the options' identity, so every context that has it gets an internal
    ///     service provider of its own, and EF Core refuses a process that builds more than twenty. An extension the
    ///     context carries anyway adds none. Added, not tried: the provider may register EF Core's own differ first, and
    ///     the last registration wins.
    /// </remarks>
    public static void Register(IServiceCollection services)
    {
        services.AddScoped<IMigrationsModelDiffer, RaskMigrationsModelDiffer>();

        // X.UpdateWhere moves each row's Version on in the statement: RowVersion.Next() is written as "Version" + 1.
        services.TryAddEnumerable(ServiceDescriptor.Scoped<Microsoft.EntityFrameworkCore.Query.IMethodCallTranslatorPlugin, RowVersionTranslatorPlugin>());

        // Keyed by name, not by a type: this file is compiled into Rask.SqlServer too, whose copy of a marker type would
        // be another type to the convention in Rask.Data that asks for it.
        services.TryAddKeyedSingleton<object>(RegisteredKey, RegisteredKey);
    }

    /// <summary>Whether this differ makes the migrations of the context <paramref name="services" /> belong to.</summary>
    /// <param name="services">EF Core's internal service provider, as a convention is handed it.</param>
    public static bool IsRegistered(IServiceProvider services) =>
        services is IKeyedServiceProvider keyed && keyed.GetKeyedService<object>(RegisteredKey) is not null;

    /// <inheritdoc />
    public override IReadOnlyList<MigrationOperation> GetDifferences(IRelationalModel? source, IRelationalModel? target)
    {
        var operations = base.GetDifferences(source, target);
        if (target is null)
        {
            return operations;
        }

        // A column or table the model stopped mapping: kept readable for one migration, dropped by the next (RetiredColumns),
        // with the copies, guards and soft-delete rules around both steps.
        operations = RetiredMigrations.Apply(operations, source, target, databaseProvider.Name, sqlGenerationHelper);
        operations = WithTenantReferences(operations, source, target);
        operations = StoreKeyRebuildOperations.Apply(
            operations,
            source,
            target,
            () => base.GetDifferences(null, target),
            databaseProvider.Name,
            sqlGenerationHelper,
            (IsStoredByTime(source), IsStoredByTime(target)));

        // An app's integer key and the columns that hold its numbers, turned into Guids in place: what EF Core writes as an
        // AlterColumn no provider can run is marked, and each provider's generator moves the column (NumbersToGuids).
        if (source is not null)
        {
            NumbersToGuids.Mark(operations, target);
        }

        operations = WithGuidOrder(operations, source, target);
        operations = WithLowerCaseGuids(operations, source, target);
        operations = WithChildTenantFills(operations, source, target);
        operations = WithNoOverlapRules(operations, source, target);
        operations = [.. operations, .. MomentsInUtc.Between(source, target, operations, AmbientClock.NamedZone)];

        // A numbering new to a table with rows, or whose rules changed, numbers the whole table once (NumberedMigration).
        operations = [.. operations, .. NumberedMigration.Between(source, target, operations)];

        // A constraint only renamed — Rask's pk_/fk_/uq_ names over an existing database — is renamed, not dropped and added.
        if (source is not null)
        {
            operations = ConstraintRenames.Apply([.. operations], source, target, databaseProvider.Name, sqlGenerationHelper);
        }

        // SQLite refuses a rename that changes only a name's case (Fuelings → fuelings): it goes through a name of its own.
        operations = CaseOnlyRenames.Apply(operations, databaseProvider.Name);

        SetDefaults(operations, target);

        // A seeded row whose table gains a column the database fills (a Version, DEFAULT 1) reads to EF Core as changed, with
        // no column to write: an UPDATE with an empty SET, which no database takes. So does one with only retired columns left.
        operations = [.. operations.Where(static o => o is not UpdateDataOperation { Columns.Length: 0 })];

        // A key or an index Rask's conventions own, on a table already there, is added only when the database lacks it.
        IfMissing.Mark(operations, target);
        TenantIndexMarks.MarkIfMissing(operations, target);
        return operations;
    }

    /// <inheritdoc />
    /// <remarks>
    ///     EF Core's own pairing of an old table with a new one — by name, then by the entity mapped to it — except that an
    ///     entity of Rask's old <c>Rask.Background</c> namespace pairs with its <c>Rask.Jobs</c> namesake: an app's snapshot
    ///     still names <c>Rask.Background.Job</c>, and a table renamed since that snapshot (<c>Job</c> → <c>jobs</c>) is
    ///     renamed, not dropped and created.
    /// </remarks>
    protected override IEnumerable<MigrationOperation> Diff(IEnumerable<ITable> source, IEnumerable<ITable> target, DiffContext diffContext) =>
        DiffCollection(
            source,
            target,
            diffContext,
            Diff,
            Add,
            Remove,
            static (s, t, _) => string.Equals(s.Schema, t.Schema, StringComparison.OrdinalIgnoreCase) &&
                                string.Equals(s.Name, t.Name, StringComparison.OrdinalIgnoreCase),
            static (s, t, _) => string.Equals(s.Name, t.Name, StringComparison.OrdinalIgnoreCase),
            static (s, t, _) => string.Equals(Moved(MainType(s).Name), MainType(t).Name, StringComparison.OrdinalIgnoreCase),
            static (s, t, _) => s.EntityTypeMappings.Any(se => t.EntityTypeMappings.Any(te =>
                string.Equals(Moved(se.TypeBase.Name), te.TypeBase.Name, StringComparison.OrdinalIgnoreCase))));

    // The entity a table is mapped to first, as EF Core's differ picks it.
    private static ITypeBase MainType(ITable table) =>
        table.EntityTypeMappings.First(static m => m.IsSharedTablePrincipal ?? true).TypeBase;

    // An entity name of Rask's old jobs namespace, under the namespace it moved to (2026-12-03).
    private static string Moved(string entity) =>
        entity.StartsWith(OldJobsNamespace, StringComparison.Ordinal) ? NewJobsNamespace + entity[OldJobsNamespace.Length..] : entity;

    /// <inheritdoc />
    /// <remarks>
    ///     A model that starts or stops storing its ids in time order is a change a migration must make, though no column
    ///     changes: an app started on it without one stops at <c>HasPendingModelChanges</c> instead of misreading the rows.
    ///     So is a SQLite column of Guids to lower (<see cref="GuidsInLowerCase" />), and a column of moments to rewrite from
    ///     the wall clock to UTC (<see cref="MomentsInUtc" />) — one the same
    ///     migration renames is a difference EF Core's differ sees already, so no renames are looked for here.
    /// </remarks>
    public override bool HasDifferences(IRelationalModel? source, IRelationalModel? target) =>
        (base.HasDifferences(source, target) && !OnlyContract(source, target)) ||
        (source is not null && target is not null && IsOrderedByTime(source) != IsOrderedByTime(target) &&
         string.Equals(databaseProvider.Name, ProviderNames.SqlServer, StringComparison.Ordinal)) ||
        (target is not null && MomentsInUtc.Owed(source, target)) ||
        (target is not null && NumberedMigration.Owed(source, target)) ||
        (target is not null && IsSqlite && GuidsInLowerCase.Between(source, target, [], sqlGenerationHelper) is not null);

    // Whether all that is left to migrate is the contract step of what the snapshot retired: the release running on it never
    // reads a retired column, so that drop is the next migration's, not a change this model is missing.
    private bool OnlyContract(IRelationalModel? source, IRelationalModel? target) =>
        source is not null && target is not null &&
        GetDifferences(source, target).All(o => RetiredMigrations.IsContract(o, source) || IsContractCompanion(o, source));

    // What the differ drops with a retired table or column: its keys, indexes and foreign keys.
    private static bool IsContractCompanion(MigrationOperation operation, IRelationalModel source) => operation switch
    {
        DropIndexOperation index when index.Table is { } table => IsRetiredTable(source, table, index.Schema),
        DropForeignKeyOperation key => IsRetiredTable(source, key.Table, key.Schema),
        DropPrimaryKeyOperation key => IsRetiredTable(source, key.Table, key.Schema),
        _ => false,
    };

    private static bool IsRetiredTable(IRelationalModel source, string table, string? schema) =>
        source.FindTable(table, schema)?.EntityTypeMappings.Any(static m => Retirement.IsRetired(m.TypeBase)) == true;

    // The tenant references the target declares and the source did not, added; the ones it no longer declares, dropped.
    private List<MigrationOperation> WithTenantReferences(
        IReadOnlyList<MigrationOperation> operations, IRelationalModel? source, IRelationalModel target)
    {
        var before = TenantReference.In(source);
        var after = TenantReference.In(target);
        var sqlite = IsSqlite;
        var created = operations.OfType<CreateTableOperation>().ToDictionary(static c => (c.Name, c.Schema));
        var dropped = operations.OfType<DropTableOperation>().Select(static d => (d.Name, d.Schema)).ToHashSet();
        var renamed = operations.OfType<RenameTableOperation>()
            .ToDictionary(static r => (r.Name, r.Schema), static r => (r.NewName ?? r.Name, r.NewSchema));
        var drops = new List<MigrationOperation>();
        var adds = new List<MigrationOperation>();

        foreach (var (table, was) in before)
        {
            // SQLite renames a table with the key its CREATE TABLE holds, and checks none by name: nothing to drop.
            if (sqlite && renamed.TryGetValue(table, out var to) && after.ContainsKey(to))
            {
                continue;
            }

            if (!dropped.Contains(table) && !created.ContainsKey(table)
                && (!after.TryGetValue(table, out var now) || now != was))
            {
                drops.Add(new DropForeignKeyOperation { Name = was.Reference.Name, Table = table.Table, Schema = table.Schema });
            }
        }

        foreach (var (table, now) in after)
        {
            var key = now.Reference.On(table.Table, table.Schema, now.Column);
            if (created.TryGetValue(table, out var create) && sqlite)
            {
                create.ForeignKeys.Add(key);
            }
            else if (!sqlite && (created.ContainsKey(table) || !before.TryGetValue(table, out var was) || was != now))
            {
                adds.Add(key);
            }
        }

        return [.. drops, .. operations, .. adds];
    }

    // The one-time rewrite of the rows a database holds when the model starts (or stops) storing its uniqueidentifier
    // columns in time order. Turning it on, it runs after the schema has changed, so a column renamed, or retyped from
    // text, by the same migration is rewritten under its new name — and before the seed data, which the model writes in
    // the stored form already; tables the migration creates are empty. Turning it off, it runs first, on the columns as
    // the database still has them.
    private IReadOnlyList<MigrationOperation> WithGuidOrder(
        IReadOnlyList<MigrationOperation> operations, IRelationalModel? source, IRelationalModel target)
    {
        var before = IsOrderedByTime(source);
        var after = IsOrderedByTime(target);
        if (source is null || before == after ||
            !string.Equals(databaseProvider.Name, ProviderNames.SqlServer, StringComparison.Ordinal))
        {
            return operations;
        }

        if (!after)
        {
            return GuidOrderRewrite.Of(source, new HashSet<(string Name, string? Schema)>(), SqlServerGuidOrder.NativeFromStored, sqlGenerationHelper) is { } back
                ? [back, .. operations]
                : operations;
        }

        var created = operations.OfType<CreateTableOperation>().Select(static c => (c.Name, c.Schema)).ToHashSet();
        if (GuidOrderRewrite.Of(target, created, SqlServerGuidOrder.StoredFromNative, sqlGenerationHelper) is not { } rewrite)
        {
            return operations;
        }

        return BeforeSeeds(operations, rewrite);
    }

    // The one-time lowering of the rows a SQLite database holds when the model starts keeping its Guids as lower-case
    // text (GuidsInLowerCase): after the schema has changed, so a column renamed by the same migration is lowered under
    // its new name, and before the seed data, which the model writes in lower case already.
    private IReadOnlyList<MigrationOperation> WithLowerCaseGuids(
        IReadOnlyList<MigrationOperation> operations, IRelationalModel? source, IRelationalModel target) =>
        IsSqlite && GuidsInLowerCase.Between(source, target, operations, sqlGenerationHelper) is { } rewrite
            ? BeforeSeeds(operations, rewrite)
            : operations;

    // The fill of each child's tenant column a migration adds (ChildTenantFill): after the schema has changed, so the
    // column is there, under its table's new name when the same migration renames it, and before the seed data.
    private IReadOnlyList<MigrationOperation> WithChildTenantFills(
        IReadOnlyList<MigrationOperation> operations, IRelationalModel? source, IRelationalModel target) =>
        ChildTenantFill.Between(source, target, operations, databaseProvider.Name, sqlGenerationHelper) is { Count: > 0 } fills
            ? BeforeSeeds(operations, [.. fills])
            : operations;

    private static List<MigrationOperation> BeforeSeeds(IReadOnlyList<MigrationOperation> operations, MigrationOperation rewrite) =>
        BeforeSeeds(operations, [rewrite]);

    private static List<MigrationOperation> BeforeSeeds(IReadOnlyList<MigrationOperation> operations, IReadOnlyList<MigrationOperation> rewrites)
    {
        var seeds = operations.ToList().FindIndex(static o => o is InsertDataOperation or UpdateDataOperation or DeleteDataOperation);
        return seeds < 0 ? [.. operations, .. rewrites] : [.. operations.Take(seeds), .. rewrites, .. operations.Skip(seeds)];
    }

    private bool IsSqlite => string.Equals(databaseProvider.Name, ProviderNames.Sqlite, StringComparison.Ordinal);

    // Whether SQL Server holds the model's Guids in the time-ordered stored form.
    private bool IsStoredByTime(IRelationalModel? model) =>
        IsOrderedByTime(model) && string.Equals(databaseProvider.Name, ProviderNames.SqlServer, StringComparison.Ordinal);

    private static bool IsOrderedByTime(IRelationalModel? model) =>
        string.Equals(model?.Model.FindAnnotation(SqlServerGuidOrder.Annotation)?.Value as string, SqlServerGuidOrder.ByTime, StringComparison.Ordinal);

    // PostgreSQL's exclusion constraints and SQL Server's triggers for an exclusive range, which no EF Core operation
    // describes: dropped first where the rule changed, went away, or its table's columns change under it (SQL Server
    // cannot alter a column its index holds), and created last, once every column is there. SQLite's triggers are its
    // migrations generator's (INoOverlapEnforcer): its table rebuilds take them with them.
    private List<MigrationOperation> WithNoOverlapRules(
        IReadOnlyList<MigrationOperation> operations, IRelationalModel? source, IRelationalModel target)
    {
        var provider = databaseProvider.Name;
        if (provider is not (ProviderNames.Postgres or ProviderNames.SqlServer))
        {
            return [.. operations];
        }

        var limit = target.Model.GetMaxIdentifierLength();
        var before = NoOverlapRules(source, provider, limit);
        var after = NoOverlapRules(target, provider, limit);
        if (before.Count == 0 && after.Count == 0)
        {
            return [.. operations];
        }

        var dropped = operations.OfType<DropTableOperation>().Select(static d => (d.Name, d.Schema)).ToHashSet();
        var reshaped = operations.Select(static o => o switch
            {
                AlterColumnOperation a => (a.Table, a.Schema),
                DropColumnOperation d => (d.Table, d.Schema),
                RenameColumnOperation r => (r.Table, r.Schema),
                _ => ((string, string?)?)null,
            })
            .OfType<(string, string?)>()
            .ToHashSet();

        var drops = before
            .Where(b => !dropped.Contains(b.Table) && (reshaped.Contains(b.Table) || !after.Contains(b)))
            .SelectMany(b => NoOverlapSql.Drop(provider, b.Rule, b.Table.Name, b.Table.Schema, limit))
            .Select(static sql => new SqlOperation { Sql = sql });
        var creates = after
            .Where(a => reshaped.Contains(a.Table) || !before.Contains(a))
            .SelectMany(static a => a.Create)
            .Distinct(StringComparer.Ordinal)
            .Select(static sql => new SqlOperation { Sql = sql });

        return [.. drops, .. operations, .. creates];
    }

    private static List<NoOverlapAt> NoOverlapRules(IRelationalModel? model, string provider, int limit) =>
        model is null
            ? []
            : [.. model.Tables.SelectMany(table => table.EntityTypeMappings
                .Select(static m => m.TypeBase).OfType<IEntityType>()
                .SelectMany(NoOverlapRule.Of)
                .Select(rule => new NoOverlapAt(
                    (table.Name, table.Schema),
                    rule,
                    [.. NoOverlapSql.Create(provider, rule, table, [.. table.PrimaryKey?.Columns.Select(static c => c.Name) ?? []], limit)])))];

    // A rule on its table, equal to another when it would be created by the same statements.
    private sealed record NoOverlapAt((string Name, string? Schema) Table, NoOverlapRule Rule, IReadOnlyList<string> Create)
    {
        public bool Equals(NoOverlapAt? other) =>
            other is not null && Table == other.Table && Create.SequenceEqual(other.Create, StringComparer.Ordinal);

        public override int GetHashCode() => HashCode.Combine(Table, string.Concat(Create));
    }

    // The defaults EF Core would give wrong: an empty JSON collection is "[]", not "{}"; and the Version every aggregate has
    // starts the rows of a table that had none at 1, as a new row does.
    private static void SetDefaults(IReadOnlyList<MigrationOperation> operations, IRelationalModel target)
    {
        foreach (var operation in operations)
        {
            switch (operation)
            {
                case AddColumnOperation { DefaultValue: EmptyObject } added when IsJsonCollection(target, added.Table, added.Schema, added.Name):
                    added.DefaultValue = EmptyArray;
                    break;
                case AlterColumnOperation { DefaultValue: EmptyObject } altered when IsJsonCollection(target, altered.Table, altered.Schema, altered.Name):
                    altered.DefaultValue = EmptyArray;
                    break;
                case AddColumnOperation { DefaultValueSql: null } versioned when IsAggregateVersion(target, versioned.Table, versioned.Schema, versioned.Name):
                    versioned.DefaultValue = FirstVersion;
                    break;
            }
        }
    }

    // The Version every aggregate has: the concurrency token Rask maps on its table (ModelBuilderExtensions.ApplyVersion), a
    // RowVersion stored as an int.
    // Named, not Columns.Version: this file is compiled into Rask.SqlServer too, which does not reference Rask.Data.
    private static bool IsAggregateVersion(IRelationalModel model, string table, string? schema, string column) =>
        string.Equals(column, VersionColumn, StringComparison.Ordinal) &&
        model.FindTable(table, schema) is { } found &&
        found.EntityTypeMappings.Any(static m => m.TypeBase is IEntityType entity &&
            entity.FindProperty(VersionColumn) is { IsConcurrencyToken: true });

    // Whether the column holds a collection of value objects as JSON: a complex collection whose container it is, on
    // an entity the table maps or inside one of its complex properties.
    private static bool IsJsonCollection(IRelationalModel model, string table, string? schema, string column) =>
        model.FindTable(table, schema)?.EntityTypeMappings.Any(m => m.TypeBase is IEntityType entity &&
            HoldsJsonCollection(entity, column)) == true;

    private static bool HoldsJsonCollection(ITypeBase type, string column) =>
        type.GetComplexProperties().Any(complex =>
            complex.ComplexType.IsMappedToJson()
                ? complex.IsCollection && string.Equals(complex.ComplexType.GetContainerColumnName(), column, StringComparison.Ordinal)
                : HoldsJsonCollection(complex.ComplexType, column));
}
#pragma warning restore EF1001
