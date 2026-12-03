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
    private const string App = "Server=db;Database=ta;User ID=ta_app;Password=x;TrustServerCertificate=True";

    [Fact]
    public void An_app_on_sql_server_without_a_destination_has_the_commands_and_no_schedule()
    {
        var services = Wire(RaskDatabaseProvider.SqlServer);

        Assert.NotNull(services.GetService<BackupRestorer>());
        Assert.Equal("ta", services.GetRequiredService<IDatabaseBackups>().Database);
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
    [InlineData("backup", true)]
    [InlineData("verify-backup", true)]
    [InlineData("drop-copy", true)]
    [InlineData("migrate", false)]
    [InlineData("pending", false)]
    public void The_backup_commands_are_told_from_the_others(string verb, bool backup)
    {
        Assert.Equal(backup, BackupCommands.Names(["db", verb]));
    }

    private static ServiceProvider Wire(RaskDatabaseProvider provider, params (string Key, string Value)[] settings)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection([new("Rask:ConnectionStrings:App", App), .. settings.Select(static s => new KeyValuePair<string, string?>(s.Key, s.Value))])
            .Build();
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddLogging();
        BackupWiring.Add(services, configuration, provider);
        return services.BuildServiceProvider();
    }
}
