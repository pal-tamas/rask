using System.Data.Common;
using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage;

namespace Rask.Data;

/// <summary>
///     Writes the uses a save recorded into each sharing table: one "insert unless there" per table, in the save's
///     transaction — <c>INSERT … ON CONFLICT DO NOTHING</c> on SQLite and PostgreSQL, <c>MERGE … WITH (HOLDLOCK)</c> on SQL
///     Server — so a use recorded already writes nothing and two saves racing to record one both commit.
/// </summary>
/// <remarks>
///     A command of ADO.NET's on the save's own connection and transaction, not EF Core's <c>ExecuteSql</c>: it runs while
///     the save is still in progress, which EF Core would refuse as a second operation on the context. Each value is bound
///     through the column's own type mapping, so a key is written exactly as EF Core writes it (a SQLite <c>Guid</c> as
///     its text, a typed id as the value it holds).
/// </remarks>
internal static class TenantSharingWrite
{
    // Two parameters a row: well under SQL Server's 2100 per command.
    private const int RowsPerCommand = 500;

    private const string SqlServer = "Microsoft.EntityFrameworkCore.SqlServer";

    /// <summary>Records <paramref name="uses" /> inside <paramref name="transaction" />.</summary>
    internal static async Task RunAsync(
        DbContext context, DbTransaction transaction, List<TenantUse> uses, CancellationToken cancellationToken)
    {
        var sql = context.GetService<ISqlGenerationHelper>();
        var merge = string.Equals(context.Database.ProviderName, SqlServer, StringComparison.Ordinal);

        foreach (var ofTable in uses.GroupBy(static u => u.Aggregate))
        {
            var sharing = context.Model.FindEntityType(TenantSharing.NameOf(ofTable.Key))
                          ?? throw new InvalidOperationException(
                              $"'{ofTable.Key.Name}' is shared by the tenants, but this context's model has no " +
                              $"'{TenantSharing.NameOf(ofTable.Key)}' table: map it with modelBuilder.ApplyRaskConventions(this).");

            var table = new Table(sharing, sql);
            var rows = ofTable
                .Select(u => (Tenant: TenantSharing.ValueFor(u.Tenant, ofTable.Key), u.Id))
                .Distinct()
                .ToList();

            foreach (var chunk in rows.Chunk(RowsPerCommand))
            {
                var command = transaction.Connection!.CreateCommand();
                await using var commandScope = command.ConfigureAwait(false);
                command.Transaction = transaction;
                if (context.Database.GetCommandTimeout() is { } timeout)
                {
                    command.CommandTimeout = timeout;
                }

                command.CommandText = merge ? table.Merge(command, chunk) : table.InsertUnlessThere(command, chunk);
                await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }
        }
    }

    // One sharing table: its name and columns as the SQL names them, and how each column's value is bound.
    private sealed class Table(IEntityType sharing, ISqlGenerationHelper sql)
    {
        private readonly IProperty _tenant = sharing.FindProperty(Columns.TenantId)!;
        private readonly IProperty _key = sharing.GetProperties().Single(p => !string.Equals(p.Name, Columns.TenantId, StringComparison.Ordinal));
        private readonly StoreObjectIdentifier _store = StoreObjectIdentifier.Table(sharing.GetTableName()!, sharing.GetSchema());

        private string Name => sql.DelimitIdentifier(_store.Name, _store.Schema);

        private string TenantColumn => sql.DelimitIdentifier(_tenant.GetColumnName(_store)!);

        private string KeyColumn => sql.DelimitIdentifier(_key.GetColumnName(_store)!);

        // INSERT INTO "ProductSharing" ("TenantId", "ProductId") VALUES (@t0, @k0), … ON CONFLICT DO NOTHING
        internal string InsertUnlessThere(DbCommand command, (object Tenant, object Id)[] rows) =>
            $"INSERT INTO {Name} ({TenantColumn}, {KeyColumn}) VALUES {Values(command, rows)} ON CONFLICT DO NOTHING";

        // MERGE … USING (VALUES …) WHEN NOT MATCHED THEN INSERT: HOLDLOCK keeps a racing save from inserting between the
        // match and the insert, and makes it wait for this one instead.
        internal string Merge(DbCommand command, (object Tenant, object Id)[] rows) =>
            $"MERGE {Name} WITH (HOLDLOCK) AS t USING (VALUES {Values(command, rows)}) AS s (t_id, k_id) " +
            $"ON t.{TenantColumn} = s.t_id AND t.{KeyColumn} = s.k_id " +
            $"WHEN NOT MATCHED THEN INSERT ({TenantColumn}, {KeyColumn}) VALUES (s.t_id, s.k_id);";

        private string Values(DbCommand command, (object Tenant, object Id)[] rows)
        {
            var values = new StringBuilder();
            for (var i = 0; i < rows.Length; i++)
            {
                var tenant = Bind(command, _tenant, "t" + i.ToString(CultureInfo.InvariantCulture), rows[i].Tenant);
                var key = Bind(command, _key, "k" + i.ToString(CultureInfo.InvariantCulture), rows[i].Id);
                values.Append(i == 0 ? "" : ", ").Append('(').Append(tenant).Append(", ").Append(key).Append(')');
            }

            return values.ToString();
        }

        private string Bind(DbCommand command, IProperty property, string name, object value)
        {
            var parameter = property.GetRelationalTypeMapping().CreateParameter(command, sql.GenerateParameterName(name), value, nullable: false);
            command.Parameters.Add(parameter);
            return sql.GenerateParameterNamePlaceholder(name);
        }
    }
}
