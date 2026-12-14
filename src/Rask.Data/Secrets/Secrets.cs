using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage;

namespace Rask.Data;

/// <summary>
///     A migration's data step over a <see cref="Secret" /> column, or a hashed one (a <c>SecretToken</c>):
///     <c>b.Data(() =&gt; Secrets.Encrypt((Partner p) =&gt; p.ApiKey));</c>
/// </summary>
/// <remarks>
///     <para>
///         A column that held a key as plain text becomes a <see cref="Secret" /> in the model, and from then on every row
///         is read through the host's <see cref="ISecrets" /> — so the text already there is put right first, row by row,
///         in the column itself: a plain text read as a ciphertext would not open. Each step reads the table and key from
///         the model, writes nothing a row already holds the right way, and runs inside the data step's transaction.
///     </para>
///     <para>
///         Rehearse it on a copy of production before the release: run the app's <c>rask db migrate</c> against the copy,
///         then read a few rows through the app.
///     </para>
/// </remarks>
public static class Secrets
{
    /// <summary>
    ///     Encrypts the plain text a <see cref="Secret" /> column still holds: a row that already opens is left as it is,
    ///     so a second run writes nothing.
    /// </summary>
    /// <typeparam name="TEntity">The entity that holds the column.</typeparam>
    /// <typeparam name="TSecret">The secret it holds.</typeparam>
    /// <param name="column">The secret, as a property of the entity: <c>(Partner p) =&gt; p.ApiKey</c>.</param>
    /// <param name="cancellationToken">Stops the step.</param>
    /// <returns>How many rows were encrypted.</returns>
    /// <exception cref="ArgumentException"><paramref name="column" /> is not a column of the entity's own table.</exception>
    public static Task<int> Encrypt<[DynamicallyAccessedMembers(DataTrimming.Entity)] TEntity, TSecret>(
        Expression<Func<TEntity, TSecret?>> column, CancellationToken cancellationToken = default)
        where TEntity : class
        where TSecret : Secret
    {
        ArgumentNullException.ThrowIfNull(column);
        var secrets = SecretKeeping.Current;
        return Rewrite<TEntity>(column, stored => Opens(secrets, stored) ? null : secrets.Protect(stored), Ambient.Or(cancellationToken));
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
    /// <exception cref="CryptographicException">A row does not open with the key ring; nothing is written.</exception>
    public static Task<int> Reencrypt<[DynamicallyAccessedMembers(DataTrimming.Entity)] TEntity, TSecret>(
        Expression<Func<TEntity, TSecret?>> column, CancellationToken cancellationToken = default)
        where TEntity : class
        where TSecret : Secret
    {
        ArgumentNullException.ThrowIfNull(column);
        var secrets = SecretKeeping.Current;
        return Rewrite<TEntity>(column, stored => secrets.Protect(secrets.Unprotect(stored)), Ambient.Or(cancellationToken));
    }

    /// <summary>
    ///     Replaces the plain text a hashed column — a <c>SecretToken</c> — still holds by its hash:
    ///     <c>b.Data(() =&gt; Secrets.Hash((ApiKey k) =&gt; k.Token));</c>. A row that already holds a stored hash is left,
    ///     so a second run writes nothing; trailing blanks a fixed-length column padded the text with are not part of it.
    /// </summary>
    /// <remarks>
    ///     A token of that very shape — 64 lowercase hex characters — cannot be told from its hash, and one longer than the
    ///     column does not fit it once the schema step has made it a hash column: rehearse on a copy of production first.
    /// </remarks>
    /// <typeparam name="TEntity">The entity that holds the column.</typeparam>
    /// <typeparam name="TToken">The hashed value it holds.</typeparam>
    /// <param name="column">The hashed value, as a property of the entity: <c>(ApiKey k) =&gt; k.Token</c>.</param>
    /// <param name="cancellationToken">Stops the step.</param>
    /// <returns>How many rows were hashed.</returns>
    /// <exception cref="ArgumentException"><paramref name="column" /> is not a column of the entity's own table.</exception>
    public static Task<int> Hash<[DynamicallyAccessedMembers(DataTrimming.Entity)] TEntity, TToken>(
        Expression<Func<TEntity, TToken?>> column, CancellationToken cancellationToken = default)
        where TEntity : class
        where TToken : class, IStoredHash
    {
        ArgumentNullException.ThrowIfNull(column);
        return Rewrite<TEntity>(column, static stored => Hashed<TToken>(stored.TrimEnd()), Ambient.Or(cancellationToken));
    }

    private static string? Hashed<TToken>(string plain)
        where TToken : IStoredHash =>
        TToken.IsStoredHash(plain) ? null : TToken.HashOf(plain);

    private static bool Opens(ISecrets secrets, string stored)
    {
        try
        {
            secrets.Unprotect(stored);
            return true;
        }
        catch (CryptographicException)
        {
            return false;
        }
    }

    // Reads each row's key and text, works out every new text first — so a row that refuses writes nothing — then writes
    // back what `rewrite` made of each; null leaves the row as it is.
    private static async Task<int> Rewrite<[DynamicallyAccessedMembers(DataTrimming.Entity)] TEntity>(
        LambdaExpression column, Func<string, string?> rewrite, CancellationToken cancellationToken)
        where TEntity : class
    {
        var context = Db.CreateContext();
        await using var contextScope = context.ConfigureAwait(false);
        var shape = SecretColumn.Of<TEntity>(context, column);
        await context.Database.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var connection = context.Database.GetDbConnection();
            var transaction = context.Database.CurrentTransaction?.GetDbTransaction();
            var rows = await Read(connection, transaction, shape, cancellationToken).ConfigureAwait(false);
            var changed = rows
                .Select(row => (row.Key, Text: rewrite(row.Text), Was: row.Text))
                .Where(static row => row.Text is not null && !string.Equals(row.Text, row.Was, StringComparison.Ordinal))
                .ToList();
            foreach (var (key, text, _) in changed)
            {
                await Write(connection, transaction, shape, key, text!, cancellationToken).ConfigureAwait(false);
            }

            return changed.Count;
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
    private sealed record SecretColumn(string Table, string Key, string Column)
    {
        internal static SecretColumn Of<[DynamicallyAccessedMembers(DataTrimming.Entity)] TEntity>(DbContext context, LambdaExpression column)
        {
            var name = (column.Body as MemberExpression)?.Member.Name
                       ?? throw new ArgumentException("Name the secret as a property of the entity: (Partner p) => p.ApiKey.", nameof(column));
            var entity = context.Model.FindEntityType(typeof(TEntity))
                         ?? throw new ArgumentException($"{typeof(TEntity).Name} is no entity of the model.", nameof(column));
            var property = entity.FindProperty(name)
                           ?? throw new ArgumentException(
                               $"{typeof(TEntity).Name}.{name} is no column of its own table: a secret inside a JSON column is moved by a data step of the app's own.",
                               nameof(column));
            var table = StoreObjectIdentifier.Create(entity, StoreObjectType.Table)
                        ?? throw new ArgumentException($"{typeof(TEntity).Name} is mapped to no table.", nameof(column));
            if (entity.FindPrimaryKey() is not { Properties: [var key] })
            {
                throw new ArgumentException(
                    $"{typeof(TEntity).Name} has a key of several columns: its secrets are moved by a data step of the app's own.", nameof(column));
            }

            var sql = context.GetService<ISqlGenerationHelper>();
            return new SecretColumn(
                sql.DelimitIdentifier(table.Name, table.Schema),
                sql.DelimitIdentifier(key.GetColumnName(table)!),
                sql.DelimitIdentifier(property.GetColumnName(table)!));
        }
    }
}
