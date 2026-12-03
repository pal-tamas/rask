using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging.Abstractions;
using Rask.Backups;

namespace Rask.Providers.E2E.Tests;

/// <summary>
/// Backups on a real SQL Server: a whole backup and the log after it restored to the newest moment and to one in between,
/// the restore swapped in with the database it replaced kept, a verification that restores and checks and drops, the
/// throwaway copy a deploy rehearses its migrations on — and the check finding a broken foreign key.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class SqlServerBackupTests : IAsyncLifetime
{
    private const string Database = "rask_backups";

    private readonly string _offsite = Path.Combine(Path.GetTempPath(), "rask-offsite-" + Guid.NewGuid().ToString("N"));

    public async ValueTask InitializeAsync()
    {
        if (!SqlServer.Available)
        {
            return;
        }

        await SqlServer.RecreateDatabaseAsync(
            Database,
            "CREATE TABLE dbo.Shops (Id int NOT NULL PRIMARY KEY, Name nvarchar(50) NOT NULL)",
            "CREATE TABLE dbo.Orders (Id int NOT NULL PRIMARY KEY, ShopId int NOT NULL CONSTRAINT FK_Orders_Shops REFERENCES dbo.Shops (Id))",
            "INSERT dbo.Shops VALUES (1, N'first'); INSERT dbo.Orders VALUES (1, 1), (2, 1);");
        foreach (var leftover in await Names("SELECT name FROM sys.databases WHERE name LIKE N'rask[_]backups[_]%'"))
        {
            await SqlServer.DropDatabaseAsync(leftover);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (SqlServer.Available)
        {
            SqlConnection.ClearAllPools();
            foreach (var leftover in await Names("SELECT name FROM sys.databases WHERE name LIKE N'rask[_]backups%'"))
            {
                await SqlServer.DropDatabaseAsync(leftover);
            }
        }

        if (Directory.Exists(_offsite))
        {
            Directory.Delete(_offsite, recursive: true);
        }
    }

    [Fact]
    public async Task A_full_and_a_log_backup_restore_whole_and_the_replaced_database_is_kept()
    {
        Assert.SkipUnless(SqlServer.Available, SqlServer.SkipReason);
        var (runner, restorer) = Backups();
        await runner.Take(BackupKind.Full, null, TestContext.Current.CancellationToken);
        await Execute("INSERT dbo.Orders VALUES (3, 1)");
        await Pause();
        await runner.Take(BackupKind.Log, null, TestContext.Current.CancellationToken);
        await Execute("INSERT dbo.Orders VALUES (4, 1)"); // after every backup: gone once restored

        var (plan, why) = await restorer.Plan(at: null, TestContext.Current.CancellationToken);
        var (check, keptAs) = await restorer.Restore(plan!, _ => { }, TestContext.Current.CancellationToken);

        Assert.Null(why);
        Assert.True(check.Whole, string.Join(" ", check.Lines()));
        Assert.Contains(("dbo.Orders", 3L), check.Rows);
        SqlConnection.ClearAllPools();
        Assert.Equal(3, await Count(Database, "dbo.Orders"));
        Assert.NotNull(keptAs);
        Assert.Equal(4, await Count(keptAs, "dbo.Orders"));
        Assert.Empty(Directory.EnumerateFiles(ProviderServer.SqlServerBackupStaging, "rask_backups_*"));
    }

    [Fact]
    public async Task A_restore_to_a_moment_replays_the_log_up_to_it_and_no_further()
    {
        Assert.SkipUnless(SqlServer.Available, SqlServer.SkipReason);
        var (runner, restorer) = Backups();
        await runner.Take(BackupKind.Full, null, TestContext.Current.CancellationToken);
        await Execute("INSERT dbo.Orders VALUES (3, 1)");
        await Pause();
        var moment = TimeProvider.System.GetUtcNow();
        await Pause();
        await Execute("INSERT dbo.Orders VALUES (4, 1)");
        await Pause();
        await runner.Take(BackupKind.Log, null, TestContext.Current.CancellationToken);

        var (plan, _) = await restorer.Plan(moment, TestContext.Current.CancellationToken);
        var (check, _) = await restorer.Restore(plan!, _ => { }, TestContext.Current.CancellationToken);

        Assert.True(check.Whole, string.Join(" ", check.Lines()));
        SqlConnection.ClearAllPools();
        Assert.Equal(3, await Count(Database, "dbo.Orders"));
    }

    [Fact]
    public async Task A_copy_only_backup_starts_no_chain_and_the_schedules_log_backups_go_on()
    {
        Assert.SkipUnless(SqlServer.Available, SqlServer.SkipReason);
        var (runner, _) = Backups();
        await runner.Take(BackupKind.Full, null, TestContext.Current.CancellationToken);
        await Pause();

        var (copy, _) = await runner.Take(BackupKind.Copy, "pre-deploy", TestContext.Current.CancellationToken);
        await Pause();
        var (log, sent) = await runner.Take(BackupKind.Log, null, TestContext.Current.CancellationToken);

        Assert.True(sent);
        Assert.Equal(BackupKind.Copy, copy.Kind);
        Assert.Equal(BackupKind.Log, log.Kind);
        Assert.True(File.Exists(Path.Combine(_offsite, copy.Path)));
    }

    [Fact]
    public async Task A_log_backup_with_no_chain_yet_is_taken_whole()
    {
        Assert.SkipUnless(SqlServer.Available, SqlServer.SkipReason);
        var (runner, _) = Backups();

        var (taken, _) = await runner.Take(BackupKind.Log, null, TestContext.Current.CancellationToken);

        Assert.Equal(BackupKind.Full, taken.Kind);
        Assert.Equal("FULL", (await Names($"SELECT recovery_model_desc FROM sys.databases WHERE name = N'{Database}'")).Single());
    }

    [Fact]
    public async Task A_verification_restores_the_newest_backup_checks_it_and_drops_it()
    {
        Assert.SkipUnless(SqlServer.Available, SqlServer.SkipReason);
        var (runner, restorer) = Backups();
        await runner.Take(BackupKind.Full, null, TestContext.Current.CancellationToken);

        var check = await restorer.Verify(_ => { }, TestContext.Current.CancellationToken);

        Assert.True(check.Whole, string.Join(" ", check.Lines()));
        Assert.Equal([("dbo.Orders", 2L), ("dbo.Shops", 1L)], check.Rows);
        Assert.Empty(await Names("SELECT name FROM sys.databases WHERE name LIKE N'rask[_]backups[_]verify[_]%'"));
    }

    [Fact]
    public async Task A_rehearsal_copy_holds_the_database_as_it_is_and_is_dropped_by_name_only()
    {
        Assert.SkipUnless(SqlServer.Available, SqlServer.SkipReason);
        var (_, restorer) = Backups();

        var copy = await restorer.Copy(TestContext.Current.CancellationToken);

        Assert.StartsWith("rask_backups_rehearsal_", copy, StringComparison.Ordinal);
        Assert.Equal(2, await Count(copy, "dbo.Orders"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => restorer.Drop(Database, TestContext.Current.CancellationToken));
        await restorer.Drop(copy, TestContext.Current.CancellationToken);
        Assert.Empty(await Names($"SELECT name FROM sys.databases WHERE name = N'{copy}'"));
        Assert.Equal(2, await Count(Database, "dbo.Orders"));
    }

    [Fact]
    public async Task The_check_finds_a_row_that_breaks_a_foreign_key()
    {
        Assert.SkipUnless(SqlServer.Available, SqlServer.SkipReason);
        var (_, restorer) = Backups();
        var copy = await restorer.Copy(TestContext.Current.CancellationToken);
        await Execute("ALTER TABLE dbo.Orders NOCHECK CONSTRAINT FK_Orders_Shops; INSERT dbo.Orders VALUES (9, 42); ALTER TABLE dbo.Orders CHECK CONSTRAINT FK_Orders_Shops;", copy);

        var check = await Restorer().Check(copy, TestContext.Current.CancellationToken);

        Assert.False(check.Whole);
        Assert.Contains(check.Problems, static p => p.Contains("FK_Orders_Shops", StringComparison.Ordinal));
        await restorer.Drop(copy, TestContext.Current.CancellationToken);
    }

    private SqlServerBackups Restorer() =>
        new(new SqlServerSql(SqlServer.Database(Database)), Database, new BackupStaging(ProviderServer.SqlServerBackupStaging, "/var/opt/mssql/backup"), TimeProvider.System);

    private (BackupRunner Runner, BackupRestorer Restorer) Backups()
    {
        var staging = new BackupStaging(ProviderServer.SqlServerBackupStaging, "/var/opt/mssql/backup");
        var backups = Restorer();
        var runner = new BackupRunner(
            backups, staging, new DirectoryBackupDestination(_offsite), new DatabaseBackupOptions(), new HttpClient(), TimeProvider.System, NullLogger<BackupRunner>.Instance);
        return (runner, new BackupRestorer(backups, runner, TimeProvider.System));
    }

    // Backup names keep the second: two of one database within one would share a name.
    private static Task Pause() => Task.Delay(TimeSpan.FromSeconds(1.2), TestContext.Current.CancellationToken);

    private static async Task Execute(string sql, string database = Database)
    {
        await using var connection = new SqlConnection(SqlServer.Database(database));
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new SqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    private static async Task<int> Count(string database, string table)
    {
        await using var connection = new SqlConnection(SqlServer.Database(database));
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new SqlCommand($"SELECT COUNT(*) FROM {table}", connection);
        return (int)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
    }

    private static async Task<IReadOnlyList<string>> Names(string sql)
    {
        await using var connection = new SqlConnection(SqlServer.Database("master"));
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new SqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        var names = new List<string>();
        while (await reader.ReadAsync(TestContext.Current.CancellationToken))
        {
            names.Add(reader.GetString(0));
        }

        return names;
    }
}
