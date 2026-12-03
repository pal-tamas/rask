using Microsoft.Data.SqlClient;

namespace Rask.Backups;

/// <summary>
/// <see cref="ISqlServerSql"/> over SqlClient: a connection of its own a statement (unpooled — a restore, a swap and a drop
/// must hold nothing open on a database afterwards), as <paramref name="login"/>.
/// </summary>
internal sealed class SqlServerSql(string login) : ISqlServerSql
{
    public async Task Execute(string database, string sql, IReadOnlyList<(string Name, object? Value)> parameters, CancellationToken cancellationToken)
    {
        await Run(database, sql, parameters, static (command, token) => command.ExecuteNonQueryAsync(token), cancellationToken).ConfigureAwait(false);
    }

    public Task<object?> Scalar(string database, string sql, CancellationToken cancellationToken) =>
        Run(database, sql, [], static (command, token) => command.ExecuteScalarAsync(token), cancellationToken);

    public Task<IReadOnlyList<object?[]>> Rows(string database, string sql, IReadOnlyList<(string Name, object? Value)> parameters, CancellationToken cancellationToken) =>
        Run(database, sql, parameters, ReadAll, cancellationToken);

    private static async Task<IReadOnlyList<object?[]>> ReadAll(SqlCommand command, CancellationToken cancellationToken)
    {
        var rows = new List<object?[]>();
        var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        await using (reader.ConfigureAwait(false))
        {
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                var row = new object[reader.FieldCount];
                reader.GetValues(row);
                rows.Add([.. row.Select(static value => value is DBNull ? null : value)]);
            }
        }

        return rows;
    }

    private async Task<T> Run<T>(
        string database, string sql, IReadOnlyList<(string Name, object? Value)> parameters, Func<SqlCommand, CancellationToken, Task<T>> run,
        CancellationToken cancellationToken)
    {
        var connection = new SqlConnection(new SqlConnectionStringBuilder(login) { InitialCatalog = database, Pooling = false }.ConnectionString);
        await using (connection.ConfigureAwait(false))
        {
            var command = new SqlCommand(sql, connection) { CommandTimeout = 0 };
            await using (command.ConfigureAwait(false))
            {
                foreach (var (name, value) in parameters)
                {
                    command.Parameters.AddWithValue(name, value ?? DBNull.Value);
                }

                try
                {
                    await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
                    return await run(command, cancellationToken).ConfigureAwait(false);
                }
                catch (SqlException e)
                {
                    throw new SqlServerFailureException(e.Number, e.Class, [.. e.Errors.Cast<SqlError>().Select(static error => error.Message)], e);
                }
            }
        }
    }
}
