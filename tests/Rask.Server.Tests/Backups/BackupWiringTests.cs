using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Rask.Backups;

namespace Rask.Server.Tests.Backups;

/// <summary>
/// An app on SQL Server gets backups from configuration alone: the commands always, the schedule once a destination is
/// set; an app on SQLite gets none of it — its backups are the CLI's file copy and Litestream.
/// </summary>
public sealed class BackupWiringTests
{
    private const string App = "Server=db;Database=tracker;User ID=tracker_app;Password=x;TrustServerCertificate=True";

    private const string Postgres = "Host=pg-rask;Port=5432;Database=billing;Username=billing_app;Password=s3cret;SSL Mode=Disable";

    [Fact]
    public void An_app_on_sql_server_without_a_destination_has_the_commands_and_no_schedule()
    {
        var services = Wire(RaskDatabaseProvider.SqlServer);

        Assert.NotNull(services.GetService<BackupRestorer>());
        Assert.Equal("tracker", services.GetRequiredService<IDatabaseBackups>().Database);
        Assert.Null(services.GetRequiredService<BackupRunner>().Destination);
        Assert.DoesNotContain(services.GetServices<IHostedService>(), static s => s is DatabaseBackupService);
    }

    [Fact]
    public void A_destination_starts_the_schedule_and_stages_in_sql_servers_own_backup_directory()
    {
        var services = Wire(RaskDatabaseProvider.SqlServer, ("Rask:Backups:Destination", "https://acct.blob.core.windows.net/backups"), ("Rask:Backups:Sas", "sp=c&sig=x"));

        Assert.IsType<AzureBlobBackupDestination>(services.GetRequiredService<BackupRunner>().Destination);
        Assert.Equal("/var/opt/mssql/backup", services.GetRequiredService<BackupStaging>().Directory);
        Assert.Contains(services.GetServices<IHostedService>(), static s => s is DatabaseBackupService);
    }

    [Fact]
    public void A_destination_that_is_a_path_is_a_directory()
    {
        var services = Wire(RaskDatabaseProvider.SqlServer, ("Rask:Backups:Destination", "/mnt/backups"));

        Assert.IsType<DirectoryBackupDestination>(services.GetRequiredService<BackupRunner>().Destination);
    }

    [Fact]
    public void An_app_on_sqlite_gets_no_server_backups()
    {
        var services = Wire(RaskDatabaseProvider.Sqlite, ("Rask:Backups:Destination", "/mnt/backups"));

        Assert.Null(services.GetService<BackupRestorer>());
    }

    [Fact]
    public void Settings_that_cannot_run_stop_the_start_naming_the_key()
    {
        var refused = Assert.Throws<InvalidOperationException>(() => Wire(RaskDatabaseProvider.SqlServer, ("Rask:Backups:FullEvery", "00:00:00")));

        Assert.Contains("Rask:Backups:FullEvery", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_backup_command_on_an_app_without_server_backups_exits_four_and_says_why()
    {
        var services = Wire(RaskDatabaseProvider.Sqlite);
        var error = new StringWriter();

        var exit = await BackupCommands.RunAsync(services, ["db", "backup"], new StringWriter(), error, CancellationToken.None);

        Assert.Equal(BackupCommands.NotHere, exit);
        Assert.Contains("SQLite", error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Where_names_the_provider_the_server_and_the_database_and_never_the_password()
    {
        var services = Wire(RaskDatabaseProvider.SqlServer);
        var output = new StringWriter();

        var exit = await BackupCommands.RunAsync(services, ["db", "where"], output, new StringWriter(), CancellationToken.None);

        Assert.Equal(0, exit);
        Assert.Equal("provider=sqlserver server=db database=tracker", output.ToString().Trim());
    }

    [Fact]
    public async Task An_app_on_postgres_has_no_backups_of_its_own_and_says_the_box_takes_them()
    {
        var services = Wire(RaskDatabaseProvider.Postgres, connectionString: Postgres);
        var output = new StringWriter();
        var error = new StringWriter();

        var exit = await BackupCommands.RunAsync(services, ["db", "backup", "--label", "pre-deploy"], output, error, CancellationToken.None);

        Assert.Equal(BackupCommands.OnTheBox, exit);
        Assert.Null(services.GetService<BackupRunner>());
        Assert.DoesNotContain(services.GetServices<IHostedService>(), static s => s is DatabaseBackupService);
        Assert.Equal("provider=postgres server=pg-rask database=billing", output.ToString().Trim());
        Assert.Contains("--remote", error.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("s3cret", output.ToString() + error.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Host=pg-rask:5432;Database=billing;Username=u;Password=p", "pg-rask")]
    [InlineData("Server=tcp:mssql-tracker,1433;Initial Catalog=billing;User ID=u;Password=p", "mssql-tracker")]
    [InlineData("Data Source=db.internal;Database=billing", "db.internal")]
    public void The_server_is_the_host_alone(string connectionString, string server)
    {
        Assert.Equal(server, DatabaseWhere.Of(RaskDatabaseProvider.Postgres, connectionString).Server);
    }

    [Theory]
    [InlineData("Host=pg-rask;Username=u")]
    [InlineData("Database=billing")]
    [InlineData("Host=pg rask;Database=billing")]
    [InlineData("Host=pg-rask;Database=es'zaf")]
    public void A_connection_string_naming_no_plain_server_or_database_is_refused(string connectionString)
    {
        Assert.Throws<InvalidOperationException>(() => DatabaseWhere.Of(RaskDatabaseProvider.Postgres, connectionString));
    }

    [Fact]
    public async Task Where_on_an_app_whose_connection_string_names_no_database_fails_saying_why()
    {
        var services = Wire(RaskDatabaseProvider.Postgres, connectionString: "Host=pg-rask;Username=u;Password=s3cret");
        var error = new StringWriter();

        var exit = await BackupCommands.RunAsync(services, ["db", "where"], new StringWriter(), error, CancellationToken.None);

        Assert.Equal(1, exit);
        Assert.Contains("names no server", error.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("s3cret", error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Where_on_an_app_on_sqlite_exits_four()
    {
        var exit = await BackupCommands.RunAsync(Wire(RaskDatabaseProvider.Sqlite), ["db", "where"], new StringWriter(), new StringWriter(), CancellationToken.None);

        Assert.Equal(BackupCommands.NotHere, exit);
    }

    [Fact]
    public void A_moment_without_a_zone_is_read_as_utc()
    {
        var options = BackupCommands.Options.Parse(["--at", "2026-12-03 09:15", "--dry-run"]);

        Assert.Null(options.Error);
        Assert.Equal(new DateTimeOffset(2026, 12, 3, 9, 15, 0, TimeSpan.Zero), options.At);
        Assert.True(options.DryRun);
    }

    [Fact]
    public void A_moment_that_is_none_is_refused_with_an_example()
    {
        var options = BackupCommands.Options.Parse(["--at", "yesterday"]);

        Assert.Contains("2026-12-03T09:15:00Z", options.Error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("where", true)]
    [InlineData("backup", true)]
    [InlineData("verify-backup", true)]
    [InlineData("drop-copy", true)]
    [InlineData("migrate", false)]
    [InlineData("pending", false)]
    public void The_backup_commands_are_told_from_the_others(string verb, bool backup)
    {
        Assert.Equal(backup, BackupCommands.Names(["db", verb]));
    }

    private static ServiceProvider Wire(RaskDatabaseProvider provider, params (string Key, string Value)[] settings) =>
        Wire(provider, App, settings);

    private static ServiceProvider Wire(RaskDatabaseProvider provider, string connectionString, params (string Key, string Value)[] settings)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection([new("Rask:ConnectionStrings:App", connectionString), .. settings.Select(static s => new KeyValuePair<string, string?>(s.Key, s.Value))])
            .Build();
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddLogging();
        BackupWiring.Add(services, configuration, provider);
        return services.BuildServiceProvider();
    }
}
