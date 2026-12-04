using System.Data.Common;
using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage;

namespace Rask.Data;

/// <summary>
///     One sharing table as SQL names it — <c>product_sharings (tenant_id, product_id)</c> by Rask's names — and the
///     statements written to it: insert unless there, as a list of values or from a query, and delete.
/// </summary>
/// <remarks>
///     Each value is bound through the column's own type mapping, so a key is written exactly as EF Core writes it (a
///     SQLite <c>Guid</c> as its text, a typed id as the value it holds). On SQL Server an insert is a <c>MERGE … WITH
///     (HOLDLOCK)</c>, which keeps a racing save from inserting between the match and the insert; elsewhere it is
///     <c>INSERT … ON CONFLICT DO NOTHING</c>.
/// </remarks>
internal sealed class SharingTable
{
    private const string SqlServer = "Microsoft.EntityFrameworkCore.SqlServer";

    private readonly ISqlGenerationHelper _sql;
    private readonly bool _merge;
    private readonly StoreObjectIdentifier _store;

    private SharingTable(IEntityType sharing, Type aggregate, ISqlGenerationHelper sql, bool merge)
    {
        _sql = sql;
        _merge = merge;
        Tenant = sharing.FindProperty(Columns.TenantId)!;
        Key = sharing.FindProperty(TenantSharing.KeyOf(aggregate))!;
        _store = StoreObjectIdentifier.Table(sharing.GetTableName()!, sharing.GetSchema());
    }

    /// <summary>The <c>TenantId</c> column's property.</summary>
    internal IProperty Tenant { get; }

    /// <summary>The shared row's key column's property: <c>ProductId</c>.</summary>
    internal IProperty Key { get; }

    private string Name => _sql.DelimitIdentifier(_store.Name, _store.Schema);

    private string TenantColumn => _sql.DelimitIdentifier(Tenant.GetColumnName(_store)!);

    private string KeyColumn => _sql.DelimitIdentifier(Key.GetColumnName(_store)!);

    /// <summary><paramref name="aggregate" />'s sharing table in <paramref name="context" />'s model.</summary>
    /// <exception cref="InvalidOperationException">The model maps none.</exception>
    internal static SharingTable Of(DbContext context, Type aggregate) =>
        new(
            context.Model.FindEntityType(TenantSharing.NameOf(aggregate))
            ?? throw new InvalidOperationException(
                $"'{aggregate.Name}' is shared by the tenants, but this context's model has no " +
                $"'{TenantSharing.NameOf(aggregate)}' table: map it with modelBuilder.ApplyRaskConventions(this)."),
            aggregate,
            context.GetService<ISqlGenerationHelper>(),
            string.Equals(context.Database.ProviderName, SqlServer, StringComparison.Ordinal));

    /// <summary>Inserts each of <paramref name="rows" /> the table does not hold yet.</summary>
    internal string InsertUnlessThere(DbCommand command, (object Tenant, object Id)[] rows)
    {
        var values = new StringBuilder();
        for (var i = 0; i < rows.Length; i++)
        {
            var tenant = Bind(command, Tenant, "t" + i.ToString(CultureInfo.InvariantCulture), rows[i].Tenant);
            var key = Bind(command, Key, "k" + i.ToString(CultureInfo.InvariantCulture), rows[i].Id);
            values.Append(i == 0 ? "" : ", ").Append('(').Append(tenant).Append(", ").Append(key).Append(')');
        }

        return _merge
            ? Merge($"VALUES {values}")
            : $"INSERT INTO {Name} ({TenantColumn}, {KeyColumn}) VALUES {values} ON CONFLICT DO NOTHING";
    }

    /// <summary>
    ///     Inserts each row <paramref name="select" /> reads that the table does not hold yet: a query of two columns, the
    ///     tenant and the key, with a <c>WHERE</c> of its own (which SQLite needs to tell its upsert from a join).
    /// </summary>
    internal string InsertSelectedUnlessThere(string select) =>
        _merge
            ? Merge(select)
            : $"INSERT INTO {Name} ({TenantColumn}, {KeyColumn}) {select} ON CONFLICT DO NOTHING";

    /// <summary>Deletes <paramref name="row" />.</summary>
    internal string Delete(DbCommand command, (object Tenant, object Id) row) =>
        $"DELETE FROM {Name} WHERE {TenantColumn} = {Bind(command, Tenant, "t0", row.Tenant)} " +
        $"AND {KeyColumn} = {Bind(command, Key, "k0", row.Id)}";

    /// <summary>
    ///     <c>UPDATE ProductSharing SET CategoryId = @v0 WHERE TenantId = @t AND ProductId = @k</c>: one row's per-tenant
    ///     values, each column with the value it now holds.
    /// </summary>
    internal string Update(DbCommand command, (object Tenant, object Id) row, IReadOnlyList<(IProperty Column, object? Value)> values)
    {
        var set = string.Join(", ", values.Select((v, i) =>
            $"{_sql.DelimitIdentifier(v.Column.GetColumnName(_store)!)} = {Bind(command, v.Column, "v" + i.ToString(CultureInfo.InvariantCulture), v.Value)}"));
        return $"UPDATE {Name} SET {set} WHERE {TenantColumn} = {Bind(command, Tenant, "t", row.Tenant)} " +
               $"AND {KeyColumn} = {Bind(command, Key, "k", row.Id)}";
    }

    /// <summary>Binds <paramref name="value" /> as <paramref name="property" />'s column holds it, handing back its placeholder.</summary>
    internal string Bind(DbCommand command, IProperty property, string name, object? value)
    {
        var parameter = property.GetRelationalTypeMapping()
            .CreateParameter(command, _sql.GenerateParameterName(name), value, nullable: value is null);
        command.Parameters.Add(parameter);
        return _sql.GenerateParameterNamePlaceholder(name);
    }

    /// <summary>A table or column name of the model, delimited.</summary>
    internal string Delimit(string name, string? schema = null) => _sql.DelimitIdentifier(name, schema);

    private string Merge(string source) =>
        $"MERGE {Name} WITH (HOLDLOCK) AS t USING ({source}) AS s (t_id, k_id) " +
        $"ON t.{TenantColumn} = s.t_id AND t.{KeyColumn} = s.k_id " +
        $"WHEN NOT MATCHED THEN INSERT ({TenantColumn}, {KeyColumn}) VALUES (s.t_id, s.k_id);";
}
