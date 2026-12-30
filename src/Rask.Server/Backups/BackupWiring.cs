using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Rask.Backups;

/// <summary>
/// Registers backups for an app on a database server: the provider's half (<see cref="IDatabaseBackups"/>), the shared
/// runner and restorer the app's own commands use (<c>rask db backup|backups|restore|verify-backup</c>), and — once
/// <c>Rask:Backups:Destination</c> is set — the schedule.
/// </summary>
internal static class BackupWiring
{
    internal const string HttpClientName = "Rask.Backups";

    /// <summary>SQL Server's own backup directory: where it writes unless told otherwise, and where the staging mount goes.</summary>
    internal const string SqlServerStaging = "/var/opt/mssql/backup";

    /// <summary>
    /// Wires backups for <paramref name="provider"/>: on SQL Server the app's own; on PostgreSQL only where the database is
    /// (<see cref="DatabaseWhere"/>), since the box takes its backups — the cluster's WAL archive and the server's own tools
    /// (<c>rask db backup --remote</c>, https://rask.sh/docs/guides/database-backups/); nothing on SQLite.
    /// </summary>
    internal static void Add(IServiceCollection services, IConfiguration configuration, RaskDatabaseProvider provider)
    {
        if (provider is not (RaskDatabaseProvider.SqlServer or RaskDatabaseProvider.Postgres))
        {
            return;
        }

        // Read when asked (rask db where, or a backup command answering that the box takes them), not at start: an app
        // whose connection string names no server still starts, and says why only to the command that needs it.
        services.TryAddSingleton(sp => DatabaseWhere.Of(provider, sp.GetRequiredService<IConfiguration>()["Rask:ConnectionStrings:App"]));
        if (provider == RaskDatabaseProvider.Postgres)
        {
            return;
        }

        var options = new DatabaseBackupOptions();
        configuration.GetSection(DatabaseBackupOptions.Section).Bind(options);
        if (options.Problems().FirstOrDefault() is { } problem)
        {
            throw new InvalidOperationException(problem);
        }

        services.AddHttpClient(HttpClientName);
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton(options);
        var local = string.IsNullOrWhiteSpace(options.Staging) ? SqlServerStaging : options.Staging;
        services.AddSingleton(new BackupStaging(local, string.IsNullOrWhiteSpace(options.ServerStaging) ? local : options.ServerStaging));
        services.AddSingleton<IDatabaseBackups>(sp => SqlServerBackupsFor(sp.GetRequiredService<IConfiguration>(), sp));
        services.AddSingleton(sp => new BackupRunner(
            sp.GetRequiredService<IDatabaseBackups>(),
            sp.GetRequiredService<BackupStaging>(),
            Destination(options, sp.GetRequiredService<IHttpClientFactory>().CreateClient(HttpClientName)),
            options,
            sp.GetRequiredService<IHttpClientFactory>().CreateClient(HttpClientName),
            sp.GetRequiredService<TimeProvider>(),
            sp.GetRequiredService<ILogger<BackupRunner>>()));
        services.AddSingleton(sp => new BackupRestorer(
            sp.GetRequiredService<IDatabaseBackups>(), sp.GetRequiredService<BackupRunner>(), sp.GetRequiredService<TimeProvider>()));

        if (options.Scheduled)
        {
            services.AddSingleton<IHostedService>(sp => new DatabaseBackupService(
                sp.GetRequiredService<BackupRunner>(),
                sp.GetRequiredService<BackupRestorer>(),
                options,
                sp.GetRequiredService<TimeProvider>(),
                sp.GetRequiredService<ILogger<DatabaseBackupService>>()));
        }
    }

    // The app's database, through the backups login when one is given (it creates and drops databases), else the app's.
    private static SqlServerBackups SqlServerBackupsFor(IConfiguration configuration, IServiceProvider services)
    {
        var app = configuration["Rask:ConnectionStrings:App"]
                  ?? throw new InvalidOperationException("Rask:ConnectionStrings:App is not set, so there is no database to back up.");
        var login = configuration["Rask:ConnectionStrings:Backups"] is { Length: > 0 } backups ? backups : app;
        return new SqlServerBackups(
            new SqlServerSql(login), SqlServerBackups.DatabaseOf(app), services.GetRequiredService<BackupStaging>(), services.GetRequiredService<TimeProvider>());
    }

    /// <summary>The destination <paramref name="options"/> name: an Azure Blob container, a directory, or none.</summary>
    internal static IBackupDestination? Destination(DatabaseBackupOptions options, HttpClient http)
    {
        var destination = options.Destination?.Trim();
        if (string.IsNullOrEmpty(destination))
        {
            return null;
        }

        if (!destination.StartsWith("http://", StringComparison.OrdinalIgnoreCase) && !destination.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            return new DirectoryBackupDestination(destination);
        }

        var address = AzureBlobAddress.Parse(destination, out var why)
                      ?? throw new InvalidOperationException($"{DatabaseBackupOptions.Section}:Destination: {why}");
        return new AzureBlobBackupDestination(address, Blank(options.Sas), Blank(options.ReadSas), http);
    }

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
