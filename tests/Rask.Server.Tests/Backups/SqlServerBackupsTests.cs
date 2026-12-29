using Rask.Backups;

namespace Rask.Server.Tests.Backups;

/// <summary>
/// What SQL Server is told, statement by statement: a backup with its checksum, compressed by the server or gzipped by
/// Rask, COPY_ONLY outside the schedule, the full recovery model seen to; a restore beside the database to a moment on the
/// server's clock; the swap that keeps the replaced database; the copy and its drop; the check. The same SQL is proved
/// against a real server in the providers gate (SqlServerBackupTests there).
/// </summary>
public sealed class SqlServerBackupsTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 9, 15, 0, TimeSpan.Zero);

    private readonly string _staging = Path.Combine(Path.GetTempPath(), "rask-sqlbackups-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_staging))
        {
            Directory.Delete(_staging, recursive: true);
        }
    }

    [Fact]
    public async Task A_log_backup_is_checksummed_and_compressed_by_a_server_that_can()
    {
        var sql = new FakeSql(_staging) { Edition = "Developer Edition (64-bit)" };

        var taken = await Backups(sql).BackUp(BackupKind.Log, null, TestContext.Current.CancellationToken);

        Assert.Equal("tracker_log_20261203T091500Z.trn", taken.File);
        var backup = Assert.Single(sql.Statements, static s => s.Sql.StartsWith("BACKUP", StringComparison.Ordinal));
        Assert.Equal("BACKUP LOG @db TO DISK = @file WITH CHECKSUM, INIT, FORMAT, COMPRESSION", backup.Sql);
        Assert.Equal("tracker", backup.Database);
        Assert.Equal(("@file", (object?)Path.Combine(_staging, taken.File)), backup.Parameters[1]);
        Assert.True(File.Exists(Path.Combine(_staging, taken.File)));
    }

    [Fact]
    public async Task On_express_the_server_cannot_compress_so_rask_gzips_the_file()
    {
        var sql = new FakeSql(_staging) { Edition = "Express Edition (64-bit)" };

        var taken = await Backups(sql).BackUp(BackupKind.Full, null, TestContext.Current.CancellationToken);

        Assert.Equal("tracker_full_20261203T091500Z.bak.gz", taken.File);
        Assert.DoesNotContain(sql.Statements, static s => s.Sql.Contains("COMPRESSION", StringComparison.Ordinal));
        Assert.True(File.Exists(Path.Combine(_staging, taken.File)));
        Assert.False(File.Exists(Path.Combine(_staging, taken.ServerFile)));
    }

    [Fact]
    public async Task A_copy_is_copy_only_and_leaves_the_recovery_model_alone()
    {
        var sql = new FakeSql(_staging) { Model = "SIMPLE" };

        var taken = await Backups(sql).BackUp(BackupKind.Copy, "pre-deploy", TestContext.Current.CancellationToken);

        Assert.Equal(BackupKind.Copy, taken.Kind);
        Assert.Contains(sql.Statements, static s => s.Sql.EndsWith(", COPY_ONLY, COMPRESSION", StringComparison.Ordinal));
        Assert.DoesNotContain(sql.Statements, static s => s.Sql.Contains("RECOVERY FULL", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_database_in_the_simple_model_is_set_to_full_and_backed_up_whole_first()
    {
        var sql = new FakeSql(_staging) { Model = "SIMPLE" };

        var taken = await Backups(sql).BackUp(BackupKind.Log, null, TestContext.Current.CancellationToken);

        Assert.Equal(BackupKind.Full, taken.Kind);
        Assert.Contains(sql.Statements, static s => s.Sql == "ALTER DATABASE CURRENT SET RECOVERY FULL");
    }

    [Fact]
    public async Task A_log_backup_the_server_refuses_for_want_of_a_base_is_taken_whole()
    {
        var sql = new FakeSql(_staging) { RefuseLog = true };

        var taken = await Backups(sql).BackUp(BackupKind.Log, null, TestContext.Current.CancellationToken);

        Assert.Equal(BackupKind.Full, taken.Kind);
        Assert.Equal(2, sql.Statements.Count(static s => s.Sql.StartsWith("BACKUP", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Another_refusal_of_a_backup_is_not_hidden()
    {
        var sql = new FakeSql(_staging) { RefuseEvery = true };

        await Assert.ThrowsAsync<SqlServerFailureException>(() => Backups(sql).BackUp(BackupKind.Full, null, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_restore_moves_every_file_beside_the_servers_own_and_stops_at_the_moment_on_the_servers_clock()
    {
        var sql = new FakeSql(_staging) { ServerAheadMinutes = 60 };

        await Backups(sql).Restore(
            [Path.Combine(_staging, "tracker_full.bak.restore"), Path.Combine(_staging, "tracker_log.trn.restore")], "tracker_restore_20261203091500", Now, TestContext.Current.CancellationToken);

        var restore = sql.Statements.Where(static s => s.Sql.StartsWith("RESTORE", StringComparison.Ordinal) && !s.Sql.Contains("FILELISTONLY", StringComparison.Ordinal)).ToList();
        Assert.Equal(3, restore.Count);
        Assert.Equal("RESTORE DATABASE @target FROM DISK = @file WITH MOVE @logical0 TO @physical0, MOVE @logical1 TO @physical1, CHECKSUM, NORECOVERY", restore[0].Sql);
        Assert.Contains(("@physical0", (object?)"/var/opt/mssql/data/tracker_restore_20261203091500_1.mdf"), restore[0].Parameters);
        Assert.Contains(("@physical1", (object?)"/var/opt/mssql/log/tracker_restore_20261203091500_2.ldf"), restore[0].Parameters);
        Assert.Equal("RESTORE LOG @target FROM DISK = @file WITH CHECKSUM, NORECOVERY, STOPAT = @at", restore[1].Sql);
        Assert.Contains(("@at", (object?)new DateTime(2026, 12, 3, 10, 15, 0)), restore[1].Parameters);
        Assert.Equal("RESTORE DATABASE @target WITH RECOVERY", restore[2].Sql);
        Assert.All(restore, static s => Assert.Equal("master", s.Database));
    }

    [Fact]
    public async Task A_restore_to_the_newest_backup_replays_the_log_whole()
    {
        var sql = new FakeSql(_staging);

        await Backups(sql).Restore(
            [Path.Combine(_staging, "a.bak.restore"), Path.Combine(_staging, "b.trn.restore")], "tracker_verify_20261203091500", null, TestContext.Current.CancellationToken);

        Assert.Contains(sql.Statements, static s => s.Sql == "RESTORE LOG @target FROM DISK = @file WITH CHECKSUM, NORECOVERY");
        Assert.DoesNotContain(sql.Statements, static s => s.Sql.Contains("DATEDIFF", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_restore_into_a_name_that_could_break_the_sql_is_refused()
    {
        var sql = new FakeSql(_staging);

        await Assert.ThrowsAsync<InvalidOperationException>(() => Backups(sql).Restore(["x"], "tracker]; DROP DATABASE [tracker", null, TestContext.Current.CancellationToken));

        Assert.Empty(sql.Statements);
    }

    [Fact]
    public async Task The_swap_keeps_the_replaced_database_under_its_new_name_in_one_batch()
    {
        var sql = new FakeSql(_staging);

        await Backups(sql).Swap("tracker_restore_20261203091500", "tracker_before_20261203091500", TestContext.Current.CancellationToken);

        var swap = Assert.Single(sql.Statements);
        Assert.Contains("ALTER DATABASE [tracker] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;", swap.Sql, StringComparison.Ordinal);
        Assert.Contains("ALTER DATABASE [tracker] MODIFY NAME = [tracker_before_20261203091500];", swap.Sql, StringComparison.Ordinal);
        Assert.Contains("ALTER DATABASE [tracker_restore_20261203091500] MODIFY NAME = [tracker];", swap.Sql, StringComparison.Ordinal);
        Assert.Contains("THROW;", swap.Sql, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_swap_with_anything_but_the_apps_own_copies_is_refused()
    {
        var sql = new FakeSql(_staging);

        await Assert.ThrowsAsync<InvalidOperationException>(() => Backups(sql).Swap("other", "tracker_before_20261203091500", TestContext.Current.CancellationToken));

        Assert.Empty(sql.Statements);
    }

    [Fact]
    public async Task A_copy_is_a_copy_only_backup_restored_under_its_name_in_the_simple_model_and_its_file_deleted()
    {
        var sql = new FakeSql(_staging);

        await Backups(sql).Copy("tracker_rehearsal_20261203091500", TestContext.Current.CancellationToken);

        Assert.Contains(sql.Statements, static s => s.Sql == "BACKUP DATABASE @db TO DISK = @file WITH CHECKSUM, INIT, FORMAT, COPY_ONLY");
        Assert.Contains(sql.Statements, static s => s.Sql.StartsWith("RESTORE DATABASE @target FROM DISK", StringComparison.Ordinal)
                                                    && s.Parameters.Contains(("@target", "tracker_rehearsal_20261203091500")));
        Assert.Contains(sql.Statements, static s => s.Sql == "ALTER DATABASE [tracker_rehearsal_20261203091500] SET RECOVERY SIMPLE");
        Assert.Empty(Directory.EnumerateFiles(_staging));
    }

    [Fact]
    public async Task A_drop_names_only_a_copy()
    {
        var sql = new FakeSql(_staging);

        await Backups(sql).Drop("tracker_verify_20261203091500", TestContext.Current.CancellationToken);
        await Assert.ThrowsAsync<InvalidOperationException>(() => Backups(sql).Drop("tracker", TestContext.Current.CancellationToken));

        var drop = Assert.Single(sql.Statements);
        Assert.Contains("DROP DATABASE [tracker_verify_20261203091500]", drop.Sql, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_check_reports_the_rows_the_broken_keys_and_the_broken_pages()
    {
        var sql = new FakeSql(_staging)
        {
            Counts = [["dbo.Orders", 3L], ["dbo.Shops", 1L]],
            BrokenKeys = [["[dbo].[Orders]", "[FK_Orders_Shops]", "[ShopId] = '42'"]],
            BrokenPages = ["Table error: page (1:42) is out of its range."],
        };

        var check = await Backups(sql).Check("tracker_verify_20261203091500", TestContext.Current.CancellationToken);

        Assert.False(check.Whole);
        Assert.Equal([("dbo.Orders", 3L), ("dbo.Shops", 1L)], check.Rows);
        Assert.Equal(
            ["[dbo].[Orders] breaks [FK_Orders_Shops] where [ShopId] = '42'", "CHECKDB: Table error: page (1:42) is out of its range."],
            check.Problems);
        Assert.Equal("2 tables, 4 rows.", check.Lines().First());
    }

    [Fact]
    public async Task A_whole_database_checks_clean()
    {
        var sql = new FakeSql(_staging) { Counts = [["dbo.Shops", 1L]] };

        var check = await Backups(sql).Check("tracker_verify_20261203091500", TestContext.Current.CancellationToken);

        Assert.True(check.Whole);
        Assert.Single(check.Lines());
    }

    [Theory]
    [InlineData("Server=db;Database=tracker;User ID=a;Password=b", "tracker")]
    [InlineData("Data Source=db;Initial Catalog=billing;Integrated Security=true", "billing")]
    public void The_database_is_the_one_the_connection_string_names(string connectionString, string database)
    {
        Assert.Equal(database, SqlServerBackups.DatabaseOf(connectionString));
    }

    [Fact]
    public void A_connection_string_naming_no_database_has_nothing_to_back_up()
    {
        var refused = Assert.Throws<InvalidOperationException>(() => SqlServerBackups.DatabaseOf("Server=db;User ID=a;Password=b"));

        Assert.Contains("names no database", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_restored_file_on_a_windows_server_is_named_with_its_separator()
    {
        var path = SqlServerBackups.PhysicalPath(@"C:\Data\", "tracker_restore_20261203091500", 1, isLog: false);

        Assert.Equal(@"C:\Data\tracker_restore_20261203091500_1.mdf", path);
    }

    private SqlServerBackups Backups(FakeSql sql) =>
        new(sql, "tracker", new BackupStaging(_staging, _staging), new ManualClock(Now));

    private sealed record Statement(string Database, string Sql, IReadOnlyList<(string Name, object? Value)> Parameters);

    /// <summary>A SQL Server that writes a backup's file where it is told to, and answers the catalog as set.</summary>
    private sealed class FakeSql(string staging) : ISqlServerSql
    {
        public List<Statement> Statements { get; } = [];

        public string Edition { get; init; } = "Developer Edition (64-bit)";

        public string Model { get; init; } = "FULL";

        public bool RefuseLog { get; init; }

        public bool RefuseEvery { get; init; }

        public int ServerAheadMinutes { get; init; }

        public object?[][] Counts { get; init; } = [];

        public object?[][] BrokenKeys { get; init; } = [];

        public string[] BrokenPages { get; init; } = [];

        public async Task Execute(string database, string sql, IReadOnlyList<(string Name, object? Value)> parameters, CancellationToken cancellationToken)
        {
            Statements.Add(new Statement(database, sql, parameters));
            if ((RefuseLog && sql.StartsWith("BACKUP LOG", StringComparison.Ordinal)) || (RefuseEvery && sql.StartsWith("BACKUP", StringComparison.Ordinal)))
            {
                throw new SqlServerFailureException(SqlServerBackups.NoChainYet, 16, ["BACKUP LOG cannot be performed because there is no current database backup."]);
            }

            if (sql.StartsWith("BACKUP", StringComparison.Ordinal))
            {
                Directory.CreateDirectory(staging);
                await File.WriteAllTextAsync((string)parameters.Single(static p => p.Name == "@file").Value!, "pages", cancellationToken);
            }

            if (sql.StartsWith("DBCC CHECKDB", StringComparison.Ordinal) && BrokenPages.Length > 0)
            {
                throw new SqlServerFailureException(8928, 16, BrokenPages);
            }
        }

        public Task<object?> Scalar(string database, string sql, CancellationToken cancellationToken)
        {
            Statements.Add(new Statement(database, sql, []));
            object? answer = sql.Contains("recovery_model_desc", StringComparison.Ordinal) ? Model
                : sql.Contains("'Edition'", StringComparison.Ordinal) ? Edition
                : sql.Contains("InstanceDefaultDataPath", StringComparison.Ordinal) ? "/var/opt/mssql/data/"
                : sql.Contains("InstanceDefaultLogPath", StringComparison.Ordinal) ? "/var/opt/mssql/log"
                : sql.Contains("DATEDIFF", StringComparison.Ordinal) ? ServerAheadMinutes
                : null;
            return Task.FromResult(answer);
        }

        public Task<IReadOnlyList<object?[]>> Rows(string database, string sql, IReadOnlyList<(string Name, object? Value)> parameters, CancellationToken cancellationToken)
        {
            Statements.Add(new Statement(database, sql, parameters));
            IReadOnlyList<object?[]> rows = sql.Contains("FILELISTONLY", StringComparison.Ordinal)
                ? [["tracker", "/var/opt/mssql/data/tracker.mdf", "D", "PRIMARY", 0L, 0L, 1L], ["tracker_log", "/var/opt/mssql/data/tracker_log.ldf", "L", null, 0L, 0L, 2L]]
                : sql.Contains("CHECKCONSTRAINTS", StringComparison.Ordinal) ? BrokenKeys
                : Counts;
            return Task.FromResult(rows);
        }
    }
}
