using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations.Operations;

namespace Rask.Data;

/// <summary>
///     The foreign keys and indexes Rask's own conventions put on a table that is already there — the key to the tenant
///     (<see cref="TenantReference" />), a <c>BelongsTo</c>'s key, the index over either's columns, and a tenant's
///     aggregate's index over its tenant (<see cref="TenantIndexConvention" />) — which a migration adds only when the
///     database does not have them yet.
/// </summary>
/// <remarks>
///     <para>
///         A migration snapshot that lost one of them (an older Rask that did not write it down, a snapshot merged by hand)
///         while the database kept it gets it added again by the next migration, and a plain <c>ADD CONSTRAINT</c> then
///         stops on the name the database already has. These objects are Rask's to name and to make, so their operation
///         carries <see cref="Annotation" /> into the migration file, and each provider's generator writes the add behind a
///         check of the catalog — a note (<c>PRINT</c>, <c>RAISE NOTICE</c>) when it keeps the one there.
///     </para>
///     <para>
///         Only these: a key or an index the app wrote itself, or one on a table the migration creates, is added as EF Core
///         writes it, so a mistake of the app's still fails where it is.
///     </para>
/// </remarks>
internal static class IfMissing
{
    /// <summary>The operation annotation that marks an add as one the database may have already.</summary>
    internal const string Annotation = "Rask:IfMissing";

    /// <summary>Whether <paramref name="operation" /> is an add Rask's conventions own.</summary>
    /// <param name="operation">An operation of a migration.</param>
    internal static bool IsMarked(MigrationOperation operation) => operation[Annotation] is true;

    /// <summary>The note a provider leaves when the database has the object already.</summary>
    /// <param name="kind">"foreign key" or "index".</param>
    /// <param name="name">The object's name.</param>
    /// <param name="table">Its table.</param>
    /// <param name="schema">The table's schema, or null.</param>
    internal static string Kept(string kind, string name, string table, string? schema) =>
        $"Rask: the {kind} {name} is on {(schema is null ? table : schema + "." + table)} already, so the migration kept it.";

    /// <summary>
    ///     Marks every add of <paramref name="operations" /> that one of Rask's conventions owns, on a table already there.
    /// </summary>
    /// <param name="operations">A migration's operations, as the differ found them.</param>
    /// <param name="target">The model the migration brings the database to.</param>
    internal static void Mark(IReadOnlyList<MigrationOperation> operations, IRelationalModel target)
    {
        var created = operations.OfType<CreateTableOperation>().Select(static c => (c.Name, c.Schema)).ToHashSet();
        var tenants = TenantReference.In(target);

        foreach (var operation in operations)
        {
            var owned = operation switch
            {
                AddForeignKeyOperation key when !created.Contains((key.Table, key.Schema)) =>
                    IsTenantKey(tenants, key) || OwnedKeys(target, key.Table, key.Schema).Any(c => string.Equals(c.Name, key.Name, StringComparison.Ordinal)),
                CreateIndexOperation index when !created.Contains((index.Table, index.Schema)) =>
                    OwnedColumns(target, tenants, index.Table, index.Schema).Any(columns => columns.SequenceEqual(index.Columns, StringComparer.Ordinal)),
                _ => false,
            };

            if (owned)
            {
                operation[Annotation] = true;
            }
        }
    }

    private static bool IsTenantKey(
        Dictionary<(string Table, string? Schema), (string Column, TenantReference Reference)> tenants, AddForeignKeyOperation key) =>
        tenants.TryGetValue((key.Table, key.Schema), out var tenant) &&
        string.Equals(tenant.Reference.Name, key.Name, StringComparison.Ordinal);

    // The column lists of the keys and indexes Rask owns on the table: its tenant's, its tenant index's, and each BelongsTo's.
    private static IEnumerable<string[]> OwnedColumns(
        IRelationalModel target,
        Dictionary<(string Table, string? Schema), (string Column, TenantReference Reference)> tenants,
        string table,
        string? schema)
    {
        if (tenants.TryGetValue((table, schema), out var tenant))
        {
            yield return [tenant.Column];
        }

        foreach (var column in TenantIndexColumns(target.Model, table, schema))
        {
            yield return [column];
        }

        foreach (var key in OwnedKeys(target, table, schema))
        {
            yield return [.. key.Columns.Select(static c => c.Name)];
        }
    }

    // The tenant column of each tenant's aggregate the table holds, whose index over it alone is Rask's (TenantIndexConvention).
    private static IEnumerable<string> TenantIndexColumns(IModel model, string table, string? schema) =>
        model.GetEntityTypes()
            .Where(e => string.Equals(e.GetTableName(), table, StringComparison.Ordinal) &&
                        string.Equals(e.GetSchema(), schema, StringComparison.Ordinal) &&
                        TenantIndexConvention.Indexes(e))
            .Select(e => e.FindProperty(Columns.TenantId)!.GetColumnName(StoreObjectIdentifier.Table(table, schema)))
            .OfType<string>();

    // The table's foreign keys that are BelongsTo references: Rask maps each over an indexer property of its own
    // (BelongsToRelationships), where a key the app wrote is over a property of the class.
    private static IEnumerable<IForeignKeyConstraint> OwnedKeys(IRelationalModel target, string table, string? schema) =>
        target.FindTable(table, schema)?.ForeignKeyConstraints.Where(static c => c.MappedForeignKeys.All(IsBelongsTo)) ?? [];

    private static bool IsBelongsTo(IForeignKey key) =>
        !key.DeclaringEntityType.IsPropertyBag && key.Properties.All(static p => p.IsIndexerProperty());
}
