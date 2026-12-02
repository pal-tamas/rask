using System.Data.Common;
using Microsoft.EntityFrameworkCore;

namespace Rask.Data;

/// <summary>
///     Writes the uses a save recorded into each sharing table — one "insert unless there" per table, in the save's
///     transaction, so a use recorded already writes nothing and two saves racing to record one both commit — and the
///     uses they reach: a shared row a used one names (<see cref="TenantSharingReach" />).
/// </summary>
/// <remarks>
///     A command of ADO.NET's on the save's own connection and transaction, not EF Core's <c>ExecuteSql</c>: it runs while
///     the save is still in progress, which EF Core would refuse as a second operation on the context.
/// </remarks>
internal static class TenantSharingWrite
{
    // Two parameters a row: well under SQL Server's 2100 per command.
    internal const int RowsPerCommand = 500;

    /// <summary>Records <paramref name="uses" /> inside <paramref name="transaction" />.</summary>
    internal static Task RunAsync(
        DbContext context, DbTransaction transaction, List<TenantUse> uses, CancellationToken cancellationToken) =>
        RunAsync(context, transaction.Connection!, transaction, uses, cancellationToken);

    /// <summary>Records <paramref name="uses" /> on <paramref name="connection" />, open, inside <paramref name="transaction" /> when there is one.</summary>
    internal static async Task RunAsync(
        DbContext context, DbConnection connection, DbTransaction? transaction, List<TenantUse> uses, CancellationToken cancellationToken)
    {
        foreach (var ofTable in uses.GroupBy(static u => u.Aggregate))
        {
            var table = SharingTable.Of(context, ofTable.Key);
            var rows = ofTable
                .Select(u => (Tenant: TenantSharing.ValueFor(u.Tenant, ofTable.Key), u.Id))
                .Distinct()
                .ToList();

            foreach (var chunk in rows.Chunk(RowsPerCommand))
            {
                var command = Command(context, connection, transaction);
                await using var commandScope = command.ConfigureAwait(false);
                command.CommandText = table.InsertUnlessThere(command, chunk);
                await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }
        }

        await TenantSharingReach.RunAsync(context, connection, transaction, uses, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Removes <paramref name="use" /> on <paramref name="connection" />, open, inside <paramref name="transaction" /> when there is one.</summary>
    internal static async Task RemoveAsync(
        DbContext context, DbConnection connection, DbTransaction? transaction, TenantUse use, CancellationToken cancellationToken)
    {
        var table = SharingTable.Of(context, use.Aggregate);
        var command = Command(context, connection, transaction);
        await using var commandScope = command.ConfigureAwait(false);
        command.CommandText = table.Delete(command, (TenantSharing.ValueFor(use.Tenant, use.Aggregate), use.Id));
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>A command on <paramref name="connection" />, in <paramref name="transaction" />, with the context's timeout.</summary>
    internal static DbCommand Command(DbContext context, DbConnection connection, DbTransaction? transaction)
    {
        var command = connection.CreateCommand();
        command.Transaction = transaction;
        if (context.Database.GetCommandTimeout() is { } timeout)
        {
            command.CommandTimeout = timeout;
        }

        return command;
    }
}
