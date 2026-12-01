using System.Data.Common;
using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Rask.Data;

/// <summary>
///     A use of a shared row reaches the shared rows it names: a tenant that uses a product uses its provider too, when the
///     provider is shared as well — so the tenant's <c>Product.Include(p =&gt; p.Provider)</c> never loses a product to the
///     provider's filter.
/// </summary>
/// <remarks>
///     Written in the database, in the same transaction as the uses it follows, one statement per reference and level:
///     <c>INSERT INTO ProviderSharing SELECT DISTINCT @tenant, ProviderId FROM Product WHERE Id IN (@k0, …)</c>, the next
///     level selecting from the rows the one before reached. Nothing is read back into the process. A chain longer than
///     <see cref="MostLevels" /> stops there, which a cycle of references would otherwise never do.
/// </remarks>
internal static class TenantSharingReach
{
    private const int MostLevels = 8;

    /// <summary>Records the uses <paramref name="uses" /> reach, on <paramref name="connection" />, inside <paramref name="transaction" />.</summary>
    internal static async Task RunAsync(
        DbContext context, DbConnection connection, DbTransaction? transaction, List<TenantUse> uses, CancellationToken cancellationToken)
    {
        foreach (var start in uses.GroupBy(static u => (u.Aggregate, u.Tenant)))
        {
            if (!References(context.Model, start.Key.Aggregate).Any())
            {
                continue;
            }

            foreach (var ids in start.Select(static u => u.Id).Distinct().Chunk(TenantSharingWrite.RowsPerCommand))
            {
                var command = TenantSharingWrite.Command(context, connection, transaction);
                await using var commandScope = command.ConfigureAwait(false);
                command.CommandText = Statements(context, command, start.Key.Aggregate, start.Key.Tenant, ids);
                await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }
        }
    }

    // Every level's statement, each reading the keys the level before reached.
    private static string Statements(DbContext context, DbCommand command, Type aggregate, Guid tenant, object[] ids)
    {
        var first = SharingTable.Of(context, aggregate);
        var tenantValue = first.Bind(command, first.Tenant, "rt", TenantSharing.ValueFor(tenant, aggregate));
        var keys = string.Join(", ", ids.Select((id, i) => first.Bind(command, first.Key, "rk" + i.ToString(CultureInfo.InvariantCulture), id)));

        var statements = new StringBuilder();
        var pending = new Queue<(Type Aggregate, string Keys, int Level)>();
        pending.Enqueue((aggregate, keys, 0));

        while (pending.TryDequeue(out var level))
        {
            var source = EntityOf(context.Model, level.Aggregate)!;
            var store = StoreObjectIdentifier.Table(source.GetTableName()!, source.GetSchema());
            var table = first.Delimit(store.Name, store.Schema);
            var key = first.Delimit(source.FindPrimaryKey()!.Properties[0].GetColumnName(store)!);

            foreach (var reference in References(context.Model, level.Aggregate))
            {
                var named = first.Delimit(reference.Properties[0].GetColumnName(store)!);
                var reached = SharingTable.Of(context, reference.PrincipalEntityType.ClrType);

                var insert = reached.InsertSelectedUnlessThere(
                    $"SELECT DISTINCT {tenantValue}, {named} FROM {table} WHERE {named} IS NOT NULL AND {key} IN ({level.Keys})");
                statements.Append(insert).AppendLine(insert.EndsWith(';') ? "" : ";");

                if (level.Level + 1 < MostLevels)
                {
                    pending.Enqueue((reference.PrincipalEntityType.ClrType, $"SELECT {named} FROM {table} WHERE {key} IN ({level.Keys})", level.Level + 1));
                }
            }
        }

        return statements.ToString();
    }

    // The references a shared aggregate's own row holds to another shared aggregate.
    private static IEnumerable<IForeignKey> References(IModel model, Type aggregate) =>
        EntityOf(model, aggregate)?.GetForeignKeys().Where(static k =>
            k.Properties.Count == 1 && ConventionRegistry.IsShared(k.PrincipalEntityType.ClrType)) ?? [];

    // The aggregate's own entity type: looked up among the model's, so no type is asked for by reflection.
    private static IEntityType? EntityOf(IModel model, Type aggregate) =>
        model.GetEntityTypes().FirstOrDefault(e => !e.HasSharedClrType && e.ClrType == aggregate);
}
