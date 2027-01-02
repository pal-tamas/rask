using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage;

namespace Rask.Auth;

/// <summary>
///     Whether the release before this one ended a session or removed a passkey by its soft delete — the <c>DeletedAt</c>
///     it still stamps while both releases run side by side during a blue-green deploy. This release never maps that
///     column (it is retired: kept for one migration, dropped by the next), so it asks for it by the row's own shape.
/// </summary>
/// <remarks>
///     <para>
///         One read: <c>SELECT *</c> of the row by its key, and the column looked for in the columns the database answers
///         with — so whether <c>DeletedAt</c> is still there is read from the same round trip that reads its value, and no
///         database error is caught. Before the expand migration and after the next release's drop the answer has no such
///         column, and the row is as live as the model says; while it is there, a value in it ends the session.
///     </para>
///     <para>
///         For this release only: the next one drops the column (deleting the stamped rows first) and carries none of this.
///     </para>
/// </remarks>
internal static class OverlapSoftDelete
{
    private const string Deleted = "deletedat";

    /// <summary>Whether the row of <typeparamref name="TEntity" /> keyed <paramref name="key" /> carries a soft delete's stamp.</summary>
    /// <typeparam name="TEntity">The table's entity: <see cref="Session" /> or <see cref="Passkey" />.</typeparam>
    /// <param name="db">An open context of the app.</param>
    /// <param name="key">The row's key.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>True when the row's DeletedAt holds a value.</returns>
    internal static async Task<bool> IsStampedAsync<TEntity>(DbContext db, Guid key, CancellationToken cancellationToken)
        where TEntity : class
    {
        if (!db.Database.IsRelational() ||
            db.Model.FindEntityType(typeof(TEntity)) is not { } entity ||
            entity.GetTableName() is not { } table ||
            entity.FindPrimaryKey()?.Properties is not [var id])
        {
            return false;
        }

        var sql = db.GetService<ISqlGenerationHelper>();
        var store = StoreObjectIdentifier.Table(table, entity.GetSchema());
        var mapping = id.GetRelationalTypeMapping();
        var connection = db.Database.GetDbConnection();
        await db.Database.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var command = connection.CreateCommand();
            await using (command.ConfigureAwait(false))
            {
                command.Transaction = db.Database.CurrentTransaction?.GetDbTransaction();
#pragma warning disable CA2100, S2077 // Identifiers only, from the model, quoted by the provider (no parameter can name a table); the key is a parameter.
                command.CommandText = $"SELECT * FROM {sql.DelimitIdentifier(table, entity.GetSchema())} WHERE {sql.DelimitIdentifier(id.GetColumnName(store)!)} = @key";
#pragma warning restore CA2100, S2077
                // The model's value: the mapping converts it to what the column stores (a SQL Server Guid in its stored order).
                command.Parameters.Add(mapping.CreateParameter(command, "@key", key));
                var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
                await using (reader.ConfigureAwait(false))
                {
                    if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                    {
                        return false;
                    }

                    for (var i = 0; i < reader.FieldCount; i++)
                    {
                        if (string.Equals(reader.GetName(i).Replace("_", "", StringComparison.Ordinal), Deleted, StringComparison.OrdinalIgnoreCase))
                        {
                            return !await reader.IsDBNullAsync(i, cancellationToken).ConfigureAwait(false);
                        }
                    }

                    return false;
                }
            }
        }
        finally
        {
            await db.Database.CloseConnectionAsync().ConfigureAwait(false);
        }
    }
}
