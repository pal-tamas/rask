using System.Data.Common;
using System.Globalization;

namespace Rask.Backups;

/// <summary>
/// Where the app's database is — its provider, its server and its name, read from <c>Rask:ConnectionStrings:App</c> — as
/// <c>rask db where</c> says it on one line: <c>provider=postgres server=pg-rask database=billing</c>. The CLI reads it to
/// know which backups an app has: on PostgreSQL the box takes them (the cluster's WAL archive, the server's own tools), so
/// the app only says where it is. Never the password, nor any other key.
/// </summary>
/// <param name="Provider">The database provider.</param>
/// <param name="Server">The server's host as the connection string names it (a container on the box's network), port dropped.</param>
/// <param name="Database">The database's name.</param>
internal sealed record DatabaseWhere(RaskDatabaseProvider Provider, string Server, string Database)
{
    // What a connection string names its server and its database by: Npgsql's and SqlClient's spellings.
    private static readonly string[] ServerKeys = ["Host", "Server", "Data Source", "Address", "Addr"];
    private static readonly string[] DatabaseKeys = ["Database", "Initial Catalog"];

    /// <summary>The line <c>rask db where</c> answers, which the CLI parses.</summary>
    public string Line => string.Create(
        CultureInfo.InvariantCulture, $"provider={ProviderName(Provider)} server={Server} database={Database}");

    /// <summary>
    /// Where <paramref name="connectionString"/> points for <paramref name="provider"/>; throws when it names no server or
    /// no database, or a name the box could not take as one plain token.
    /// </summary>
    public static DatabaseWhere Of(RaskDatabaseProvider provider, string? connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException("Rask:ConnectionStrings:App is not set, so there is no database to back up.");
        }

        var builder = new DbConnectionStringBuilder { ConnectionString = connectionString };
        var server = Value(builder, ServerKeys);
        var database = Value(builder, DatabaseKeys);
        if (server is null || database is null)
        {
            throw new InvalidOperationException(
                "Rask:ConnectionStrings:App names no server (Host=… / Server=…) or no database (Database=…), so there is nothing to back up.");
        }

        // "tcp:mssql-tracker,1433" and "pg-rask:5432" are the server pg-rask / mssql-tracker.
        server = server.Split(',')[0].Trim();
        server = server.StartsWith("tcp:", StringComparison.OrdinalIgnoreCase) ? server[4..] : server;
        server = server.Split(':')[0];
        if (!CopyNames.IsPlainHost(server) || !CopyNames.IsPlain(database))
        {
            throw new InvalidOperationException(
                "Rask:ConnectionStrings:App names a server or a database backups do not handle: letters, digits, '_', '-' and '.' only.");
        }

        return new DatabaseWhere(provider, server, database);
    }

    private static string? Value(DbConnectionStringBuilder builder, string[] keys) =>
        keys.Where(builder.ContainsKey).Select(key => builder[key] as string).FirstOrDefault(static v => !string.IsNullOrWhiteSpace(v))?.Trim();

    private static string ProviderName(RaskDatabaseProvider provider) => provider switch
    {
        RaskDatabaseProvider.Postgres => "postgres",
        RaskDatabaseProvider.SqlServer => "sqlserver",
        _ => "sqlite",
    };
}
