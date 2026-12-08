using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.EntityFrameworkCore.Storage;

namespace Rask.Data;

/// <summary>
///     The fill of a child's tenant column from its parent's, for the rows a table already holds: the step
///     <c>RaskMigrationsModelDiffer</c> adds to the migration that gives a child of a tenant-scoped aggregate its
///     <c>TenantId</c> column (<c>ChildTenantColumn</c>).
/// </summary>
/// <remarks>
///     <para>
///         One <see cref="SqlOperation" /> per child table, after the column is added: <c>UPDATE child SET TenantId =
///         (SELECT p.TenantId FROM parent p WHERE p.Id = child.ParentId) WHERE TenantId IS NULL</c> — the first parent
///         that has one when the child has several (<c>COALESCE</c>) — a parent's table before its children's, so a
///         grandchild reads a column its parent was given in the same migration. A row whose parent keys are all NULL
///         belongs to nobody and keeps NULL.
///     </para>
///     <para>
///         Not exclusive: the column is added nullable and the fill only writes rows that have none, so an older release
///         beside it goes on inserting its rows (with none), and its readers never ask the column. A table the migration
///         creates holds no row to fill, and the first migration has no source.
///     </para>
///     <para>
///         Read off the model alone — the child's mark and its keys to the parents whose collections hold it — since the
///         file is compiled into <c>Rask.SqlServer</c> as well, which has no registry of the app's types.
///     </para>
/// </remarks>
internal static class ChildTenantFill
{
    // TenantParents.Annotation and Columns.TenantId, named here: Rask.SqlServer compiles this file without either.
    private const string ThroughParent = "Rask:TenantThroughParent";
    private const string TenantId = "TenantId";

    // The same ceiling the aggregate's other walks keep.
    private const int Deepest = 4;

    /// <summary>
    ///     The fills a migration from <paramref name="source" /> to <paramref name="target" /> needs: one for each child
    ///     table both have whose tenant column the target has and the source does not, parents first.
    /// </summary>
    /// <param name="source">The model the database has, or null for the first migration.</param>
    /// <param name="target">The model the migration moves to.</param>
    /// <param name="operations">The migration's other steps, whose renames the fill follows.</param>
    /// <param name="provider">The EF Core provider's name, which decides how an UPDATE names the row it writes.</param>
    /// <param name="sql">The provider's identifier quoting.</param>
    internal static IReadOnlyList<SqlOperation> Between(
        IRelationalModel? source,
        IRelationalModel target,
        IReadOnlyList<MigrationOperation> operations,
        string provider,
        ISqlGenerationHelper sql)
    {
        if (source is null)
        {
            return [];
        }

        var fills = new List<(int Depth, string Table, SqlOperation Fill)>();
        foreach (var child in target.Model.GetEntityTypes().Where(static e => e.FindAnnotation(ThroughParent)?.Value is true))
        {
            if (Column(child) is not { } stamped ||
                target.FindTable(stamped.Table.Name, stamped.Table.Schema) is not { IsExcludedFromMigrations: false } table ||
                table.FindColumn(stamped.Column) is not { } column ||
                SourceSchema.Table(source, table, operations) is not { } before ||
                SourceSchema.Column(before, table, column, operations) is not null ||
                Parents(child) is not { Count: > 0 } parents)
            {
                continue;
            }

            fills.Add((Depth(child, 0), table.Name, new SqlOperation { Sql = Fill(child, table, stamped.Column, parents, provider, sql) }));
        }

        return [.. fills.OrderBy(static f => f.Depth).ThenBy(static f => f.Table, StringComparer.Ordinal).Select(static f => f.Fill)];
    }

    // The child's table and the name its tenant column has there, or null when it maps none.
    private static (StoreObjectIdentifier Table, string Column)? Column(IEntityType entityType)
    {
        if (entityType.GetTableName() is not { } name || entityType.FindProperty(TenantId) is not { } tenant)
        {
            return null;
        }

        var table = StoreObjectIdentifier.Table(name, entityType.GetSchema());
        return tenant.GetColumnName(table) is { } column ? (table, column) : null;
    }

    // The keys to each parent whose collection holds the child and which keeps a tenant column of its own.
    private static List<IForeignKey> Parents(IEntityType child) =>
        [.. child.GetForeignKeys().Where(key =>
            key.PrincipalToDependent is { IsCollection: true } &&
            !ReferenceEquals(key.PrincipalEntityType, child) &&
            Column(key.PrincipalEntityType) is not null)];

    // How far below its root a child is: its parents' tables are filled before its own.
    private static int Depth(IEntityType type, int depth)
    {
        if (depth >= Deepest || type.FindAnnotation(ThroughParent)?.Value is not true)
        {
            return 0;
        }

        var parents = Parents(type);
        return parents.Count == 0 ? 0 : 1 + parents.Min(key => Depth(key.PrincipalEntityType, depth + 1));
    }

    private static string Fill(
        IEntityType child, ITable table, string column, List<IForeignKey> parents, string provider, ISqlGenerationHelper sql)
    {
        var row = sql.DelimitIdentifier("child");
        var target = sql.DelimitIdentifier(column);
        var text = new StringBuilder()
            .Append("-- Rask: each ").Append(child.ShortName()).AppendLine(" row takes the tenant of the parent that holds it");

        // SQL Server names the row it writes in a FROM; PostgreSQL and SQLite by an alias on the table itself, and neither
        // lets the column being set carry it.
        if (string.Equals(provider, ProviderNames.SqlServer, StringComparison.Ordinal))
        {
            text.Append("UPDATE ").Append(row).Append(" SET ").Append(row).Append('.').Append(target).Append(" = ");
            Parent(text, child, row, parents, sql);
            text.Append(" FROM ").Append(sql.DelimitIdentifier(table.Name, table.Schema)).Append(" AS ").Append(row);
        }
        else
        {
            text.Append("UPDATE ").Append(sql.DelimitIdentifier(table.Name, table.Schema)).Append(" AS ").Append(row)
                .Append(" SET ").Append(target).Append(" = ");
            Parent(text, child, row, parents, sql);
        }

        return text.Append(" WHERE ").Append(row).Append('.').Append(target).Append(" IS NULL;").ToString();
    }

    // (SELECT p.TenantId FROM parent p WHERE p.Id = child.ParentId), or the first of several that has one.
    private static void Parent(StringBuilder text, IEntityType child, string row, List<IForeignKey> parents, ISqlGenerationHelper sql)
    {
        var childTable = StoreObjectIdentifier.Table(child.GetTableName()!, child.GetSchema());
        if (parents.Count > 1)
        {
            text.Append("COALESCE(");
        }

        for (var i = 0; i < parents.Count; i++)
        {
            var key = parents[i];
            var parent = key.PrincipalEntityType;
            var (parentTable, parentColumn) = Column(parent)!.Value;
            var alias = sql.DelimitIdentifier("parent" + i.ToString(System.Globalization.CultureInfo.InvariantCulture));

            text.Append(i == 0 ? "" : ", ").Append("(SELECT ").Append(alias).Append('.').Append(sql.DelimitIdentifier(parentColumn))
                .Append(" FROM ").Append(sql.DelimitIdentifier(parentTable.Name, parentTable.Schema)).Append(" AS ").Append(alias)
                .Append(" WHERE ");

            for (var k = 0; k < key.Properties.Count; k++)
            {
                text.Append(k == 0 ? "" : " AND ")
                    .Append(alias).Append('.').Append(sql.DelimitIdentifier(key.PrincipalKey.Properties[k].GetColumnName(parentTable)!))
                    .Append(" = ")
                    .Append(row).Append('.').Append(sql.DelimitIdentifier(key.Properties[k].GetColumnName(childTable)!));
            }

            text.Append(')');
        }

        if (parents.Count > 1)
        {
            text.Append(')');
        }
    }
}
