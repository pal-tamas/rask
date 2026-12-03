using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage;

namespace Rask.Data;

/// <summary>
///     A migration's data step over a secret column, for the text that was stored before it was one:
///     <c>b.Data(() =&gt; Secrets.Encrypt((Partner p) =&gt; p.ApiKey));</c>
/// </summary>
/// <remarks>
///     <para>
///         A column that held a key as plain text becomes a <see cref="Secret" /> (or a <see cref="SecretHash" />) in the
///         model, and from then on every row is read through the key ring — so the text already there is put right first,
///         row by row, in the column itself: a secret loaded as plain text would not open. Each step reads the table and key
///         from the model, writes nothing a row already holds the right way, and runs inside the data step's transaction.
///     </para>
///     <para>
///         Rehearse it on a copy of production before the release: run the app's <c>rask db migrate</c> against the copy,
///         then read a few rows through the app.
///     </para>
/// </remarks>
public static class Secrets
{
    /// <summary>
    ///     Encrypts the plain text a <see cref="Secret" /> column still holds: a row that already opens with the key ring is
    ///     left as it is, so a second run writes nothing.
    /// </summary>
    /// <typeparam name="TEntity">The entity that holds the column.</typeparam>
    /// <typeparam name="TSecret">The secret it holds.</typeparam>
    /// <param name="column">The secret, as a property of the entity: <c>(Partner p) =&gt; p.ApiKey</c>.</param>
    /// <param name="cancellationToken">Stops the step.</param>
    /// <returns>How many rows were encrypted.</returns>
    /// <exception cref="ArgumentException"><paramref name="column" /> is not a column of the entity's own table.</exception>
    public static Task<int> Encrypt<[DynamicallyAccessedMembers(DataTrimming.Entity)] TEntity, TSecret>(Expression<Func<TEntity, TSecret?>> column, CancellationToken cancellationToken = default)
        where TEntity : class
        where TSecret : Secret, IStoredSecret<TSecret>
    {
        var protector = SecretKeeping.Protector<TSecret>();
        return Rewrite<TEntity>(column, stored => Opens(protector, stored) ? null : protector.Protect(stored), Ambient.Or(cancellationToken));
    }

    /// <summary>
    ///     Encrypts every <see cref="Secret" /> of the column again with the key ring's current key: once a key is to be
    ///     revoked, run this before revoking it, as a ciphertext under a revoked key no longer opens.
    /// </summary>
    /// <typeparam name="TEntity">The entity that holds the column.</typeparam>
    /// <typeparam name="TSecret">The secret it holds.</typeparam>
    /// <param name="column">The secret, as a property of the entity: <c>(Partner p) =&gt; p.ApiKey</c>.</param>
    /// <param name="cancellationToken">Stops the step.</param>
    /// <returns>How many rows were encrypted again.</returns>
    /// <exception cref="ArgumentException"><paramref name="column" /> is not a column of the entity's own table.</exception>
    /// <exception cref="CryptographicException">A row does not open with the key ring.</exception>
    public static Task<int> Reencrypt<[DynamicallyAccessedMembers(DataTrimming.Entity)] TEntity, TSecret>(Expression<Func<TEntity, TSecret?>> column, CancellationToken cancellationToken = default)
        where TEntity : class
        where TSecret : Secret, IStoredSecret<TSecret>
    {
        var protector = SecretKeeping.Protector<TSecret>();
        return Rewrite<TEntity>(column, stored => protector.Protect(protector.Unprotect(stored)), Ambient.Or(cancellationToken));
    }

    /// <summary>
    ///     Replaces the plain text a <see cref="SecretHash" /> column still holds by its hash. A row that already holds 64
    ///     lowercase hex characters is taken for a hash and left, so a second run writes nothing — a key of that very shape
    ///     cannot be told from its hash, so rehearse on a copy first.
    /// </summary>
    /// <typeparam name="TEntity">The entity that holds the column.</typeparam>
    /// <typeparam name="THash">The hashed secret it holds.</typeparam>
    /// <param name="column">The hashed secret, as a property of the entity: <c>(EszafKey k) =&gt; k.Key</c>.</param>
    /// <param name="cancellationToken">Stops the step.</param>
    /// <returns>How many rows were hashed.</returns>
    /// <exception cref="ArgumentException"><paramref name="column" /> is not a column of the entity's own table.</exception>
    public static Task<int> Hash<[DynamicallyAccessedMembers(DataTrimming.Entity)] TEntity, THash>(Expression<Func<TEntity, THash?>> column, CancellationToken cancellationToken = default)
        where TEntity : class
        where THash : SecretHash, IStoredSecret<THash> =>
        Rewrite<TEntity>(column, static stored => IsHash(stored) ? null : SecretHash.HashOf(stored.Trim()), Ambient.Or(cancellationToken));

    private static bool Opens(IDataProtector protector, string stored)
    {
        try
        {
            protector.Unprotect(stored);
            return true;
        }
        catch (CryptographicException)
        {
            return false;
        }
    }

    private static bool IsHash(string stored) =>
        stored.Length == SecretHash.HashLength && stored.All(static c => char.IsAsciiDigit(c) || c is >= 'a' and <= 'f');

    // Reads each row's key and text, and writes back what `rewrite` makes of the text — null leaves the row as it is.
    private static async Task<int> Rewrite<[DynamicallyAccessedMembers(DataTrimming.Entity)] TEntity>(LambdaExpression column, Func<string, string?> rewrite, CancellationToken cancellationToken)
        where TEntity : class
    {
        var context = Db.CreateContext();
        await using var contextScope = context.ConfigureAwait(false);
        var shape = ColumnOf<TEntity>(context, column);
        await context.Database.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var connection = context.Database.GetDbConnection();
            var transaction = context.Database.CurrentTransaction?.GetDbTransaction();
            var rows = await Read(connection, transaction, shape, cancellationToken).ConfigureAwait(false);
            var written = 0;
            foreach (var (key, text) in rows)
            {
                if (rewrite(text) is { } next && !string.Equals(next, text, StringComparison.Ordinal))
                {
                    await Write(connection, transaction, shape, key, next, cancellationToken).ConfigureAwait(false);
                    written++;
                }
            }

            return written;
        }
        finally
        {
            await context.Database.CloseConnectionAsync().ConfigureAwait(false);
        }
    }

    private static async Task<List<(object Key, string Text)>> Read(
        DbConnection connection, DbTransaction? transaction, SecretColumn shape, CancellationToken cancellationToken)
    {
        var command = connection.CreateCommand();
        await using var commandScope = command.ConfigureAwait(false);
        command.Transaction = transaction;
#pragma warning disable CA2100, S2077 // the table and its columns are the model's, delimited by the provider; no value is in the text
        command.CommandText = $"SELECT {shape.Key}, {shape.Column} FROM {shape.Table} WHERE {shape.Column} IS NOT NULL";
#pragma warning restore CA2100, S2077
        var rows = new List<(object, string)>();
        var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        await using (reader.ConfigureAwait(false))
        {
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                rows.Add((reader.GetValue(0), reader.GetString(1)));
            }
        }

        return rows;
    }

    private static async Task Write(
        DbConnection connection, DbTransaction? transaction, SecretColumn shape, object key, string text, CancellationToken cancellationToken)
    {
        var command = connection.CreateCommand();
        await using var commandScope = command.ConfigureAwait(false);
        command.Transaction = transaction;
#pragma warning disable CA2100, S2077 // the table and its columns are the model's, delimited by the provider; the values are parameters
        command.CommandText = $"UPDATE {shape.Table} SET {shape.Column} = @text WHERE {shape.Key} = @key";
#pragma warning restore CA2100, S2077
        Add(command, "@text", text);
        Add(command, "@key", key);
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private static void Add(DbCommand command, string name, object value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }

    // The table, the key column and the secret's column, as the provider writes them.
    private static SecretColumn ColumnOf<[DynamicallyAccessedMembers(DataTrimming.Entity)] TEntity>(DbContext context, LambdaExpression column)
    {
        var name = (column.Body as MemberExpression)?.Member.Name
                   ?? throw new ArgumentException("Name the secret as a property of the entity: (Partner p) => p.ApiKey.", nameof(column));
        var entity = context.Model.FindEntityType(typeof(TEntity))
                     ?? throw new ArgumentException($"{typeof(TEntity).Name} is no entity of the model.", nameof(column));
        var property = entity.FindProperty(name)
                       ?? throw new ArgumentException($"{typeof(TEntity).Name}.{name} is no column of its own table: a secret inside a JSON column is moved by a data step of the app's own.", nameof(column));
        var table = StoreObjectIdentifier.Create(entity, StoreObjectType.Table)
                    ?? throw new ArgumentException($"{typeof(TEntity).Name} is mapped to no table.", nameof(column));
        if (entity.FindPrimaryKey() is not { Properties: [var key] })
        {
            throw new ArgumentException($"{typeof(TEntity).Name} has a key of several columns: its secrets are moved by a data step of the app's own.", nameof(column));
        }

        var sql = context.GetService<ISqlGenerationHelper>();
        return new SecretColumn(
            sql.DelimitIdentifier(table.Name, table.Schema),
            sql.DelimitIdentifier(key.GetColumnName(table)!),
            sql.DelimitIdentifier(property.GetColumnName(table)!));
    }

    private sealed record SecretColumn(string Table, string Key, string Column);
}
