using System.Data.Common;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Rask.Caching;

namespace Rask.Providers.E2E.Tests;

public sealed class SqlClaimDbContext(DbContextOptions<SqlClaimDbContext> options) : DbContext(options)
{
    // The conventions write the Job indexes' filters (Where) as SQL Server's own, as an app's context does.
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        ModelRegistry.ApplyConventions(configurationBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder) => modelBuilder.AddRaskJobs();
}

public sealed class SqlCacheDbContext(DbContextOptions<SqlCacheDbContext> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder) => modelBuilder.AddRaskCache();
}

public sealed class SqlBulkDbContext(DbContextOptions<SqlBulkDbContext> options) : DbContext(options)
{
    public DbSet<Order> Orders => Set<Order>();

    protected override void OnModelCreating(ModelBuilder modelBuilder) => modelBuilder.Entity<Order>().ToTable("Order");
}

/// <summary>
/// The jobs claim against a real SQL Server, through <c>UseRaskSqlServer</c> and its retrying strategy.
/// </summary>
/// <remarks>
/// Same purpose as <see cref="PostgresClaimTests"/>, different engine: under both locking READ COMMITTED and
/// RCSI, a data-modification statement takes update locks, blocks on a row another transaction is changing, and
/// re-reads it before applying its own predicate — so the loser skips the row.
/// </remarks>
[Collection(SqlServerCollection.Name)]
public sealed class SqlServerClaimTests : IAsyncLifetime
{
    private const string DatabaseName = "rask_e2e_claim";
    private readonly List<ServiceProvider> _providers = [];

    public async ValueTask InitializeAsync()
    {
        if (SqlServer.Available)
        {
            await using var db = NewContext();
            await db.Database.EnsureDeletedAsync();
            await db.Database.EnsureCreatedAsync();
        }
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var provider in _providers)
        {
            await provider.DisposeAsync();
        }

        if (SqlServer.Available)
        {
            await using var db = NewContext();
            await db.Database.EnsureDeletedAsync();
        }
    }

    [Fact]
    public async Task Twenty_concurrent_claims_never_hand_the_same_job_to_two_instances()
    {
        Assert.SkipUnless(SqlServer.Available, SqlServer.SkipReason);

        const int jobs = 200;
        await SeedAsync(jobs);

        var claimed = await ClaimTogetherAsync(instances: 20, batchSize: 25, DateTime.UtcNow);

        var ids = claimed.SelectMany(batch => batch.Select(j => j.Id)).ToList();
        Assert.Equal(ids.Count, ids.Distinct().Count());
        Assert.NotEmpty(ids);
        Assert.True(ids.Count <= jobs, $"claimed {ids.Count} of {jobs} jobs — more than exist.");
    }

    [Fact]
    public async Task An_expired_lease_is_reclaimed_by_exactly_one_of_many_instances()
    {
        Assert.SkipUnless(SqlServer.Available, SqlServer.SkipReason);

        await SeedAsync(1);
        var now = DateTime.UtcNow;
        var (first, firstDb) = NewInstance(batchSize: 10);
        await using (firstDb)
        {
            Assert.Single(await first.ClaimAsync(firstDb, now, CancellationToken.None));
        }

        var reclaimed = await ClaimTogetherAsync(instances: 10, batchSize: 10, now + TimeSpan.FromMinutes(6));

        Assert.Equal(1, reclaimed.Sum(batch => batch.Count));
    }

    [Fact]
    public async Task The_largest_allowed_batch_claims_in_one_statement()
    {
        Assert.SkipUnless(SqlServer.Available, SqlServer.SkipReason);

        // SQL Server's ceiling is 2,100 parameters per statement; EF Core 10 pads the claim's id list into
        // parameters, so the 1000-row BatchSize cap is only safe if the widest list fits.
        await SeedAsync(1000);

        var (processor, context) = NewInstance(batchSize: 1000);
        await using (context)
        {
            var batch = await processor.ClaimAsync(context, DateTime.UtcNow, CancellationToken.None);

            Assert.Equal(1000, batch.Count);
            Assert.Equal(1000, batch.Select(j => j.Id).Distinct().Count());
        }
    }

    [Fact]
    public async Task Twenty_hosts_enqueueing_the_same_work_at_once_leave_one_waiting_row()
    {
        Assert.SkipUnless(SqlServer.Available, SqlServer.SkipReason);
        var queues = Enumerable.Range(0, 20).Select(_ => NewQueue()).ToList();
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var enqueues = queues.Select(async queue =>
        {
            await start.Task;
            return await queue.Enqueue(new ProbeJob("ask"), TestContext.Current.CancellationToken).InLane("pump-7").UnlessWaiting();
        }).ToList();
        start.SetResult();
        var written = await Task.WhenAll(enqueues);

        Assert.Single(written, w => w);
        await using var db = NewContext();
        Assert.Equal(1, await db.Set<Job>().CountAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Twenty_hosts_meeting_a_key_an_older_host_claim_left_leave_one_new_waiting_row()
    {
        Assert.SkipUnless(SqlServer.Available, SqlServer.SkipReason);
        var ct = TestContext.Current.CancellationToken;
        var queues = Enumerable.Range(0, 20).Select(_ => NewQueue()).ToList();
        await queues[0].Enqueue(new ProbeJob("ask"), ct).InLane("pump-7").UnlessWaiting();
        await using (var db = NewContext())
        {
            // An older Rask.Jobs claims without knowing WaitingKey: lease and attempt, key left in place.
            await db.Set<Job>().ExecuteUpdateAsync(
                s => s.SetProperty(j => j.ClaimToken, Guid.NewGuid()).SetProperty(j => j.Attempts, 1), ct);
        }

        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var enqueues = queues.Select(async queue =>
        {
            await start.Task;
            return await queue.Enqueue(new ProbeJob("ask"), ct).InLane("pump-7").UnlessWaiting();
        }).ToList();
        start.SetResult();
        var written = await Task.WhenAll(enqueues);

        Assert.Single(written, w => w);
        await using var check = NewContext();
        Assert.Equal(2, await check.Set<Job>().CountAsync(ct));
    }

    [Fact]
    public async Task Hosts_enqueueing_the_same_work_inside_Db_Transaction_collide_without_dooming_their_transactions()
    {
        Assert.SkipUnless(SqlServer.Available, SqlServer.SkipReason);

        var hosts = await UnlessWaitingInTransactions.Run(NewQueue, NewContext);

        Assert.All(hosts, h => Assert.Null(h.Failure));
        Assert.Single(hosts, h => h.Written);
        await using var db = NewContext();
        Assert.Equal(1 + UnlessWaitingInTransactions.Hosts, await db.Set<Job>().CountAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task The_waiting_key_index_holds_only_the_rows_that_carry_a_key()
    {
        Assert.SkipUnless(SqlServer.Available, SqlServer.SkipReason);
        await using var db = NewContext();

        var filters = await db.Database
            .SqlQueryRaw<string>("SELECT filter_definition AS Value FROM sys.indexes WHERE object_id = OBJECT_ID('jobs') AND filter_definition LIKE '%waiting[_]key%'")
            .ToListAsync(TestContext.Current.CancellationToken);

        // Filtered, so the migration that adds it to a table of finished jobs builds an empty index.
        Assert.Equal("([waiting_key] IS NOT NULL)", Assert.Single(filters));
    }

    [Fact]
    public async Task The_open_job_indexes_hold_only_the_open_jobs_and_the_bell_ones_only_the_noticed()
    {
        Assert.SkipUnless(SqlServer.Available, SqlServer.SkipReason);
        await using var db = NewContext();

        var filters = await db.Database
            .SqlQueryRaw<string>(
                "SELECT name + ' ' + filter_definition AS Value FROM sys.indexes WHERE object_id = OBJECT_ID('jobs') AND filter_definition IS NOT NULL ORDER BY name")
            .ToListAsync(TestContext.Current.CancellationToken);

        Assert.Contains(filters, f => f.StartsWith("ix_jobs_run_at", StringComparison.Ordinal) && f.Contains("processed_at] IS NULL", StringComparison.Ordinal));
        Assert.Contains(filters, f => f.StartsWith("ix_jobs_lane", StringComparison.Ordinal) && f.Contains("processed_at] IS NULL", StringComparison.Ordinal));
        Assert.Contains(filters, f => f.StartsWith("ix_jobs_processed_at", StringComparison.Ordinal) && f.Contains("processed_at] IS NOT NULL", StringComparison.Ordinal));
        Assert.Contains(filters, f => f.StartsWith("ix_jobs_user_id", StringComparison.Ordinal) && f.Contains("notice] IS NOT NULL", StringComparison.Ordinal));
        Assert.Contains(filters, f => f.StartsWith("ix_jobs_tenant_id", StringComparison.Ordinal) && f.Contains("notice] IS NOT NULL", StringComparison.Ordinal));
    }

    private IJobs NewQueue()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddRaskEvents();
        services.AddRaskJobs<SqlClaimDbContext>();
        services.AddDbContextFactory<SqlClaimDbContext>(o => o.UseRaskSqlServerAt(SqlServer.Database(DatabaseName)));

        var provider = services.BuildServiceProvider();
        _providers.Add(provider);
        return provider.GetRequiredService<IJobs>();
    }

    private async Task<List<Job>[]> ClaimTogetherAsync(int instances, int batchSize, DateTime now)
    {
        // Built first, released together — see PostgresClaimTests.ClaimTogetherAsync.
        var built = Enumerable.Range(0, instances).Select(_ => NewInstance(batchSize)).ToList();
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var claims = built.Select(async instance =>
        {
            await start.Task;
            await using var db = instance.Context;
            return await instance.Processor.ClaimAsync(db, now, CancellationToken.None);
        }).ToList();

        start.SetResult();
        return await Task.WhenAll(claims);
    }

    private static async Task SeedAsync(int count)
    {
        await using var db = NewContext();
        var now = DateTime.UtcNow.AddMinutes(-1);

        for (var i = 0; i < count; i++)
        {
            var (type, payload) = JobSerializerRegistry.Serialize(new ProbeJob($"j{i}"));
            db.Set<Job>().Add(Job.For(type, payload, Timestamp.Create(now)));
        }

        await db.SaveChangesAsync();
    }

    private static SqlClaimDbContext NewContext() =>
        new(new DbContextOptionsBuilder<SqlClaimDbContext>().UseRaskSqlServerAt(SqlServer.Database(DatabaseName)).Options);

    private (JobProcessor<SqlClaimDbContext> Processor, SqlClaimDbContext Context) NewInstance(int batchSize)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddRaskEvents();
        services.AddRaskJobs<SqlClaimDbContext>(o =>
        {
            o.BatchSize = batchSize;
            o.LeaseDuration = TimeSpan.FromMinutes(5);
        });
        services.AddDbContextFactory<SqlClaimDbContext>(o => o.UseRaskSqlServerAt(SqlServer.Database(DatabaseName)));

        var provider = services.BuildServiceProvider();
        _providers.Add(provider);

        var processor = provider.GetServices<IHostedService>().OfType<JobProcessor<SqlClaimDbContext>>().Single();
        return (processor, NewContext());
    }
}

/// <summary>
/// <c>XACT_ABORT</c> and <c>LOCK_TIMEOUT</c> reach the session, and are re-applied after the pool resets it.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class SqlServerSessionSettingsTests
{
    [Fact]
    public async Task Every_connection_EF_opens_carries_the_configured_settings()
    {
        Assert.SkipUnless(SqlServer.Available, SqlServer.SkipReason);

        var options = new DbContextOptionsBuilder<SqlClaimDbContext>()
            .UseRaskSqlServerAt(SqlServer.ConnectionString, o =>
            {
                o.CommandTimeout = TimeSpan.FromSeconds(30);
                o.LockTimeout = TimeSpan.FromSeconds(7);
            })
            .Options;

        // The second pass takes the same physical connection back out of the pool, after sp_reset_connection.
        for (var pass = 0; pass < 2; pass++)
        {
            await using var db = new SqlClaimDbContext(options);
            await db.Database.OpenConnectionAsync(cancellationToken: TestContext.Current.CancellationToken);
            var connection = db.Database.GetDbConnection();

            Assert.Equal(7000, await ScalarAsync(connection, "SELECT @@LOCK_TIMEOUT"));
            Assert.Equal(16384, await ScalarAsync(connection, "SELECT CAST(@@OPTIONS & 16384 AS int)"));

            // Undo both inside the session: the next open must put them back.
            await ScalarAsync(connection, "SET XACT_ABORT OFF; SET LOCK_TIMEOUT -1; SELECT 0");
            await db.Database.CloseConnectionAsync();
        }
    }

    private static async Task<int> ScalarAsync(DbConnection connection, string sql)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToInt32(await command.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
    }
}

/// <summary>The cache on SQL Server: a key past 450 characters, and many writers on one cold key.</summary>
/// <remarks>
/// Without <c>UseRaskSqlServer</c>'s key cap the table is created with an <c>nvarchar(512)</c> clustered key,
/// which SQL Server accepts with a warning and then refuses to insert a long key into.
/// </remarks>
[Collection(SqlServerCollection.Name)]
public sealed class SqlServerCacheTests : IAsyncLifetime
{
    private const string DatabaseName = "rask_e2e_cache";
    private ServiceProvider? _provider;

    public async ValueTask InitializeAsync()
    {
        if (!SqlServer.Available)
        {
            return;
        }

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContextFactory<SqlCacheDbContext>(o => o.UseRaskSqlServerAt(SqlServer.Database(DatabaseName)));
        services.AddRaskCache<SqlCacheDbContext>();
        _provider = services.BuildServiceProvider();

        await using var db = await NewContextAsync();
        await db.Database.EnsureDeletedAsync();
        await db.Database.EnsureCreatedAsync();
    }

    public async ValueTask DisposeAsync()
    {
        if (_provider is null)
        {
            return;
        }

        await using (var db = await NewContextAsync())
        {
            await db.Database.EnsureDeletedAsync();
        }

        await _provider.DisposeAsync();
    }

    [Fact]
    public async Task The_key_column_is_created_within_the_index_key_limit()
    {
        Assert.SkipUnless(SqlServer.Available, SqlServer.SkipReason);

        // Asserted on the created column, not by a round trip: a 450-character key fits nvarchar(512) too, so a
        // round trip passes with the convention deleted.
        await using var db = await NewContextAsync();
        await db.Database.OpenConnectionAsync(cancellationToken: TestContext.Current.CancellationToken);
        await using var command = db.Database.GetDbConnection().CreateCommand();
        command.CommandText =
            "SELECT CHARACTER_MAXIMUM_LENGTH FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_NAME = 'CacheEntry' AND COLUMN_NAME = 'Key'";

        Assert.Equal(450, Convert.ToInt32(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken), System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task A_key_of_the_largest_allowed_length_round_trips()
    {
        Assert.SkipUnless(SqlServer.Available, SqlServer.SkipReason);

        var cache = _provider!.GetRequiredService<IDistributedCache>();
        var key = new string('k', 450);

        await cache.SetAsync(key, "stored"u8.ToArray(), new DistributedCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(5),
        }, TestContext.Current.CancellationToken);

        Assert.Equal("stored", Encoding.UTF8.GetString((await cache.GetAsync(key, TestContext.Current.CancellationToken))!));
    }

    [Fact]
    public async Task A_longer_key_is_rejected_with_the_limit_named()
    {
        Assert.SkipUnless(SqlServer.Available, SqlServer.SkipReason);

        var cache = _provider!.GetRequiredService<IDistributedCache>();

        var error = await Assert.ThrowsAsync<ArgumentException>(() => cache.SetAsync(
            new string('k', 451),
            "stored"u8.ToArray(),
            new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(5) }, TestContext.Current.CancellationToken));

        Assert.StartsWith("The cache key is 451 characters long, and this database's cache table holds keys of at most 450.", error.Message);
    }

    [Fact]
    public async Task Fifty_concurrent_writers_on_one_cold_key_all_succeed()
    {
        Assert.SkipUnless(SqlServer.Available, SqlServer.SkipReason);

        var cache = _provider!.GetRequiredService<IDistributedCache>();
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var values = Enumerable.Range(0, 50).Select(i => $"value-{i}").ToArray();
        var sets = values.Select(async value =>
        {
            await start.Task;
            await cache.SetAsync("cold-key", Encoding.UTF8.GetBytes(value), new DistributedCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(5),
            });
        }).ToList();

        start.SetResult();
        await Task.WhenAll(sets);

        var stored = await cache.GetAsync("cold-key", TestContext.Current.CancellationToken);
        Assert.NotNull(stored);
        Assert.Contains(Encoding.UTF8.GetString(stored), values);
    }

    private Task<SqlCacheDbContext> NewContextAsync() =>
        _provider!.GetRequiredService<IDbContextFactory<SqlCacheDbContext>>().CreateDbContextAsync();
}

/// <summary>Bulk insert into a keyword-named table, bracket-quoted by SQL Server's own generation helper.</summary>
[Collection(SqlServerCollection.Name)]
public sealed class SqlServerBulkInsertTests : IAsyncLifetime
{
    private const string DatabaseName = "rask_e2e_bulk";

    public async ValueTask InitializeAsync()
    {
        if (SqlServer.Available)
        {
            await using var db = NewContext();
            await db.Database.EnsureDeletedAsync();
            await db.Database.EnsureCreatedAsync();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (SqlServer.Available)
        {
            await using var db = NewContext();
            await db.Database.EnsureDeletedAsync();
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Ten_thousand_rows_land_in_a_keyword_named_table(bool singleTransaction)
    {
        Assert.SkipUnless(SqlServer.Available, SqlServer.SkipReason);

        var orders = Enumerable.Range(0, 10_000)
            .Select(i => new Order { Id = Guid.NewGuid(), Group = $"g{i % 7}", Select = i })
            .ToList();

        await using (var db = NewContext())
        {
            var written = await db.BulkInsert(orders, o =>
            {
                o.SkipChangeTracking = true;
                o.SingleTransaction = singleTransaction;
            }, cancellationToken: TestContext.Current.CancellationToken);

            Assert.Equal(10_000, written);
        }

        await using var verify = NewContext();
        Assert.Equal(10_000, await verify.Orders.CountAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal(orders.Sum(o => (long)o.Select), await verify.Orders.SumAsync(o => (long)o.Select, cancellationToken: TestContext.Current.CancellationToken));
    }

    private static SqlBulkDbContext NewContext() =>
        new(new DbContextOptionsBuilder<SqlBulkDbContext>().UseRaskSqlServerAt(SqlServer.Database(DatabaseName)).Options);
}
