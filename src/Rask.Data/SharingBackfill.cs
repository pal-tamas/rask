using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.EntityFrameworkCore.Storage;

namespace Rask.Data;

/// <summary>
///     The migration that makes a sharing table fills it from the rows that already name the shared aggregate: an aggregate
///     turned <c>ISharedBy&lt;Tenant&gt;</c> keeps every row its tenants already use visible to them.
/// </summary>
/// <remarks>
///     <para>
///         One <c>INSERT … SELECT DISTINCT</c> per referencing table, after every other operation of the migration: a
///         tenant's root that keeps its <c>TenantId</c> gives it directly, and a child gives its parent's. A tenant kept as
///         text — a <c>Guid</c> to the sharing table and text to its own — is left out; such a table is filled by hand.
///     </para>
///     <para>
///         Read off the model alone — the sharing table says which aggregate it shares (<see cref="Annotation" />) — since
///         the differ is linked into a provider package that does not reference Rask.Data.
///     </para>
/// </remarks>
internal static class SharingBackfill
{
    /// <summary>The sharing table's annotation naming the entity type of the aggregate it shares.</summary>
    internal const string Annotation = "Rask:SharingOf";

    // Columns.TenantId, which a package without Rask.Data that links this file cannot name.
    private const string TenantId = "TenantId";

    /// <summary>The statements filling each sharing table <paramref name="operations" /> create.</summary>
    internal static IEnumerable<MigrationOperation> For(
        IReadOnlyList<MigrationOperation> operations, IRelationalModel target, ISqlGenerationHelper sql)
    {
        foreach (var created in operations.OfType<CreateTableOperation>())
        {
            if (target.FindTable(created.Name, created.Schema)?.EntityTypeMappings
                    .Select(static m => m.TypeBase).OfType<IEntityType>()
                    .FirstOrDefault(static e => e.FindAnnotation(Annotation) is not null) is not { } sharing ||
                target.Model.FindEntityType((string)sharing.FindAnnotation(Annotation)!.Value!) is not { } shared)
            {
                continue;
            }

            // The shared row's half of the table's key (TenantId, row): its other columns are the tenants' own values.
            var key = sharing.FindPrimaryKey()!.Properties.Single(static p => !string.Equals(p.Name, TenantId, StringComparison.Ordinal));
            var into = $"{Table(sharing, sql)} ({Column(sharing, TenantId, sql)}, {Column(sharing, key.Name, sql)})";
            var unless = $"AND NOT EXISTS (SELECT 1 FROM {Table(sharing, sql)} AS x WHERE x.{Column(sharing, TenantId, sql)} = r.t " +
                         $"AND x.{Column(sharing, key.Name, sql)} = r.k)";
            var selects = shared.GetReferencingForeignKeys()
                .Where(k => k.DeclaringEntityType != sharing && k.Properties.Count == 1)
                .Select(k => Select(k, sql))
                .OfType<string>();

            foreach (var select in selects)
            {
                yield return new SqlOperation { Sql = $"INSERT INTO {into} {select} {unless}" };
            }
        }
    }

    // SELECT DISTINCT r.t, r.k FROM (…the tenant and the key each referencing row gives…) AS r WHERE r.t IS NOT NULL
    private static string? Select(IForeignKey reference, ISqlGenerationHelper sql)
    {
        var dependent = reference.DeclaringEntityType;
        var named = Column(dependent, reference.Properties[0].Name, sql);

        if (dependent.FindProperty(TenantId) is { } tenant)
        {
            return KeptAsText(tenant)
                ? null
                : $"SELECT DISTINCT r.t, r.k FROM (SELECT d.{Column(dependent, tenant.Name, sql)} AS t, d.{named} AS k " +
                  $"FROM {Table(dependent, sql)} AS d WHERE d.{named} IS NOT NULL) AS r WHERE r.t IS NOT NULL";
        }

        // A child keeps no tenant: its parent's, through the key of the collection that holds it.
        if (dependent.GetForeignKeys().FirstOrDefault(static k =>
                k.PrincipalToDependent is { IsCollection: true } && k.PrincipalEntityType.FindProperty(TenantId) is not null) is not
                { Properties: [var up], PrincipalKey.Properties: [var parentKey] } held ||
            KeptAsText(held.PrincipalEntityType.FindProperty(TenantId)!))
        {
            return null;
        }

        var parent = held.PrincipalEntityType;
        return $"SELECT DISTINCT r.t, r.k FROM (SELECT p.{Column(parent, TenantId, sql)} AS t, d.{named} AS k " +
               $"FROM {Table(dependent, sql)} AS d JOIN {Table(parent, sql)} AS p ON p.{Column(parent, parentKey.Name, sql)} = d.{Column(dependent, up.Name, sql)} " +
               $"WHERE d.{named} IS NOT NULL) AS r WHERE r.t IS NOT NULL";
    }

    private static bool KeptAsText(IProperty tenant) =>
        (tenant.GetValueConverter() ?? tenant.FindTypeMapping()?.Converter)?.ProviderClrType == typeof(string);

    private static string Table(IEntityType entity, ISqlGenerationHelper sql) =>
        sql.DelimitIdentifier(entity.GetTableName()!, entity.GetSchema());

    private static string Column(IEntityType entity, string property, ISqlGenerationHelper sql) =>
        sql.DelimitIdentifier(entity.FindProperty(property)!.GetColumnName(StoreObjectIdentifier.Table(entity.GetTableName()!, entity.GetSchema()))!);
}
