using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Rask.Data.Tests;

// Tenant aggregates of each key type. None says ITenant — one assembly may say it once, and this one keeps tenant-scoped
// tables of every column type — so each test names its tenant to CurrentRows exactly as the generated code would.
public sealed class NumberShop : Aggregate<int>
{
    private NumberShop() { }

    public string Name { get; private set; } = "";

    public static NumberShop Open(int id, string name) => new() { Id = id, Name = name };

    public void Rename(string name) => Name = name;

    public new void Delete() => base.Delete();
}

public sealed class BigShop : Aggregate<long>
{
    private BigShop() { }

    public string Name { get; private set; } = "";

    public static BigShop Open(long id, string name) => new() { Id = id, Name = name };
}

public sealed class GuidShop : Aggregate<Guid>
{
    private GuidShop() { }

    public string Name { get; private set; } = "";

    public static GuidShop Open(Guid id, string name)
    {
        var shop = new GuidShop { Name = name };
        typeof(Entity<Guid>).GetProperty(nameof(Id))!.SetValue(shop, id);   // the test's own fixed key, put in place as EF Core puts a stored one (Rask gives a new entity its own: RASK239)
        return shop;
    }
}

public sealed class TextShop : Aggregate<string>
{
    private TextShop() { }

    public string Name { get; private set; } = "";

    public static TextShop Open(string id, string name) => new() { Id = id, Name = name };
}

/// <summary>
/// <c>Tenant.Current</c> is the app's own tenant row: read by the key in flight, held per key, dropped on a save, and
/// never another tenant's, nobody's, or a row that is gone.
/// </summary>
public sealed class CurrentTenantRowTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();
    private readonly QueryCounter _queries = new();

    public void Dispose()
    {
        CurrentRows.Reset();
        _sqlite.Dispose();
    }

    [Fact]
    public async Task An_int_tenant_reads_its_own_row()
    {
        await using var database = await StartAsync();
        await SeedAsync(database, NumberShop.Open(7, "Acme"), NumberShop.Open(8, "Globex"));
        UseTenant<NumberShop, NumberShopRead, int>(static key => row => row.Id == key, static row => row.Id);

        using (TenantInFlight.Use(7))
        {
            var row = CurrentRows.Tenant<NumberShopRead>();

            Assert.Equal(7, row!.Id);
            Assert.Equal("Acme", row.Name);
        }
    }

    [Fact]
    public async Task A_long_tenant_reads_its_own_row()
    {
        await using var database = await StartAsync();
        await SeedAsync(database, BigShop.Open(5_000_000_000, "Acme"), BigShop.Open(5_000_000_001, "Globex"));
        UseTenant<BigShop, BigShopRead, long>(static key => row => row.Id == key, static row => row.Id);

        using (TenantInFlight.Use(5_000_000_001))
        {
            Assert.Equal("Globex", CurrentRows.Tenant<BigShopRead>()!.Name);
        }
    }

    [Fact]
    public async Task Whether_a_tenant_exists_is_read_by_its_key_and_a_Guid_a_numbered_tenant_cannot_hold_names_none()
    {
        await using var database = await StartAsync();
        await SeedAsync(database, NumberShop.Open(7, "Acme"));
        UseTenant<NumberShop, NumberShopRead, int>(static key => row => row.Id == key, static row => row.Id);

        var seven = await CurrentRows.TenantExists(TenantNumber.ToGuid(7), TestContext.Current.CancellationToken);
        var eight = await CurrentRows.TenantExists(TenantNumber.ToGuid(8), TestContext.Current.CancellationToken);
        var notANumber = await CurrentRows.TenantExists(Guid.NewGuid(), TestContext.Current.CancellationToken);

        Assert.True(seven);
        Assert.False(eight);
        Assert.False(notANumber);
    }

    [Fact]
    public async Task Without_a_tenant_aggregate_whether_a_tenant_exists_has_no_answer()
    {
        CurrentRows.Use(new CurrentRow<NumberShopRead, int>(
            CurrentRowKind.User, typeof(NumberShop), static key => row => row.Id == key, static row => row.Id));

        var exists = await CurrentRows.TenantExists(Guid.NewGuid(), TestContext.Current.CancellationToken);

        Assert.Null(exists);
    }

    [Fact]
    public async Task A_Guid_tenant_reads_its_own_row()
    {
        var acme = Guid.NewGuid();
        await using var database = await StartAsync();
        await SeedAsync(database, GuidShop.Open(acme, "Acme"), GuidShop.Open(Guid.NewGuid(), "Globex"));
        UseTenant<GuidShop, GuidShopRead, Guid>(static key => row => row.Id == key, static row => row.Id);

        using (TenantInFlight.Use(acme))
        {
            Assert.Equal(acme, CurrentRows.Tenant<GuidShopRead>()!.Id);
        }
    }

    [Fact]
    public async Task A_string_tenant_reads_the_row_whose_text_is_its_Guid()
    {
        var acme = Guid.NewGuid();
        await using var database = await StartAsync();
        await SeedAsync(database, TextShop.Open(acme.ToString("D"), "Acme"), TextShop.Open(Guid.NewGuid().ToString("D"), "Globex"));
        UseTenant<TextShop, TextShopRead, string>(static key => row => row.Id == key, static row => row.Id);

        using (TenantInFlight.Use(acme))
        {
            Assert.Equal("Acme", CurrentRows.Tenant<TextShopRead>()!.Name);
        }
    }

    [Fact]
    public async Task Across_and_None_have_no_tenant_row()
    {
        await using var database = await StartAsync();
        await SeedAsync(database, NumberShop.Open(7, "Acme"));
        UseTenant<NumberShop, NumberShopRead, int>(static key => row => row.Id == key, static row => row.Id);
        _queries.Reset();

        using (TenantInFlight.Use(7))
        {
            using (TenantInFlight.Across())
            {
                Assert.Null(CurrentRows.Tenant<NumberShopRead>());
            }

            using (TenantInFlight.None())
            {
                Assert.Null(CurrentRows.Tenant<NumberShopRead>());
            }
        }

        Assert.Equal(0, _queries.Total);
    }

    [Fact]
    public async Task A_nested_Use_never_sees_the_outer_tenants_row()
    {
        await using var database = await StartAsync();
        await SeedAsync(database, NumberShop.Open(7, "Acme"), NumberShop.Open(8, "Globex"));
        UseTenant<NumberShop, NumberShopRead, int>(static key => row => row.Id == key, static row => row.Id);

        string outer, inner, after;
        using (TenantInFlight.Use(7))
        {
            outer = CurrentRows.Tenant<NumberShopRead>()!.Name;
            using (TenantInFlight.Use(8))
            {
                inner = CurrentRows.Tenant<NumberShopRead>()!.Name;
            }

            after = CurrentRows.Tenant<NumberShopRead>()!.Name;
        }

        Assert.Equal(("Acme", "Globex", "Acme"), (outer, inner, after));
    }

    [Fact]
    public async Task A_miss_is_one_synchronous_query_and_then_a_lookup()
    {
        await using var database = await StartAsync();
        await SeedAsync(database, NumberShop.Open(7, "Acme"));
        UseTenant<NumberShop, NumberShopRead, int>(static key => row => row.Id == key, static row => row.Id);
        _queries.Reset();

        using (TenantInFlight.Use(7))
        {
            _ = CurrentRows.Tenant<NumberShopRead>();
            _ = CurrentRows.Tenant<NumberShopRead>();
            _ = CurrentRows.Tenant<NumberShopRead>();
        }

        Assert.Equal((1, 0), (_queries.Sync, _queries.Async));
    }

    [Fact]
    public async Task Work_the_framework_starts_reads_the_row_ahead_so_the_handler_never_queries()
    {
        await using var database = await StartAsync();
        await SeedAsync(database, NumberShop.Open(7, "Acme"));
        UseTenant<NumberShop, NumberShopRead, int>(static key => row => row.Id == key, static row => row.Id);
        _queries.Reset();

        // What a job processor does before its handler: the tenant its row recorded, then the read ahead.
        string name;
        using (TenantInFlight.Use(7))
        {
            await CurrentRows.Prime(TestContext.Current.CancellationToken);
            var async = _queries.Async;
            name = CurrentRows.Tenant<NumberShopRead>()!.Name;
            Assert.Equal(1, async);
        }

        Assert.Equal("Acme", name);
        Assert.Equal((0, 1), (_queries.Sync, _queries.Async));
    }

    [Fact]
    public async Task A_tenant_whose_row_is_gone_throws_and_nothing_is_kept()
    {
        await using var database = await StartAsync();
        UseTenant<NumberShop, NumberShopRead, int>(static key => row => row.Id == key, static row => row.Id);
        _queries.Reset();

        using (TenantInFlight.Use(9))
        {
            Assert.Throws<MissingTenantException>(() => CurrentRows.Tenant<NumberShopRead>());
            Assert.Throws<MissingTenantException>(() => CurrentRows.Tenant<NumberShopRead>());
        }

        Assert.Equal(2, _queries.Sync);
    }

    [Fact]
    public async Task A_row_keyed_otherwise_than_asked_throws_and_is_not_kept()
    {
        await using var database = await StartAsync();
        await SeedAsync(database, NumberShop.Open(7, "Acme"), NumberShop.Open(8, "Globex"));

        // A lookup that finds the wrong row — a converter on the key, a bug — must not hand it over as this tenant's.
        UseTenant<NumberShop, NumberShopRead, int>(static key => row => row.Id == key + 1, static row => row.Id);
        _queries.Reset();

        using (TenantInFlight.Use(7))
        {
            Assert.Throws<InvalidOperationException>(() => CurrentRows.Tenant<NumberShopRead>());
            Assert.Throws<InvalidOperationException>(() => CurrentRows.Tenant<NumberShopRead>());
        }

        Assert.Equal(2, _queries.Sync);
    }

    [Fact]
    public async Task A_test_database_save_of_the_tenant_shows_the_new_row_at_once()
    {
        await using var database = await StartAsync();
        await SeedAsync(database, NumberShop.Open(7, "Acme"));
        UseTenant<NumberShop, NumberShopRead, int>(static key => row => row.Id == key, static row => row.Id);

        string before, after;
        using (TenantInFlight.Use(7))
        {
            before = CurrentRows.Tenant<NumberShopRead>()!.Name;

            var shop = (await NumberShop.Find(7, TestContext.Current.CancellationToken))!;
            shop.Rename("Acme Ltd");
            await shop.Save(cancellationToken: TestContext.Current.CancellationToken);

            after = CurrentRows.Tenant<NumberShopRead>()!.Name;
        }

        Assert.Equal(("Acme", "Acme Ltd"), (before, after));
    }

    [Fact]
    public async Task A_deleted_tenant_throws_once_its_delete_is_saved()
    {
        await using var database = await StartAsync();
        await SeedAsync(database, NumberShop.Open(7, "Acme"));
        UseTenant<NumberShop, NumberShopRead, int>(static key => row => row.Id == key, static row => row.Id);

        using (TenantInFlight.Use(7))
        {
            _ = CurrentRows.Tenant<NumberShopRead>();
            database.Context.Remove((await database.Context.Set<NumberShop>().SingleAsync(s => s.Id == 7, TestContext.Current.CancellationToken))!);
            await database.Context.SaveChangesAsync(TestContext.Current.CancellationToken);

            Assert.Throws<MissingTenantException>(() => CurrentRows.Tenant<NumberShopRead>());
        }
    }

    [Fact]
    public async Task Two_test_databases_side_by_side_each_read_their_own_row_for_the_same_tenant()
    {
        UseTenant<NumberShop, NumberShopRead, int>(static key => row => row.Id == key, static row => row.Id);
        var firstHasRead = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var secondHasRead = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var other = new InMemorySqlite();

        // Each its own flow, as two test classes running in parallel are: the first keeps its tenant 2 before the
        // second reads its own, and both databases stay open while the other reads.
        var first = Task.Run(async () =>
        {
            await using var database = await StartAsync();
            await SeedAsync(database, NumberShop.Open(2, "A"));
            string name;
            using (TenantInFlight.Use(2))
            {
                name = CurrentRows.Tenant<NumberShopRead>()!.Name;
                firstHasRead.SetResult();
                await secondHasRead.Task;
                name += CurrentRows.Tenant<NumberShopRead>()!.Name;
            }

            return name;
        }, TestContext.Current.CancellationToken);
        var second = Task.Run(async () =>
        {
            await using var database = await TestDatabase.Start(o => o.UseSqlite(other.ConnectionString));
            await SeedAsync(database, NumberShop.Open(2, "B"));
            await firstHasRead.Task;
            using (TenantInFlight.Use(2))
            {
                try
                {
                    return CurrentRows.Tenant<NumberShopRead>()!.Name;
                }
                finally
                {
                    secondHasRead.SetResult();
                }
            }
        }, TestContext.Current.CancellationToken);
        var names = await Task.WhenAll(first, second);

        Assert.Equal(["AA", "B"], names);
    }

    [Fact]
    public async Task A_save_of_the_tenant_in_one_database_keeps_the_row_another_database_holds()
    {
        UseTenant<NumberShop, NumberShopRead, int>(static key => row => row.Id == key, static row => row.Id);
        var firstHasRead = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var secondHasSaved = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var other = new InMemorySqlite();
        var cancellationToken = TestContext.Current.CancellationToken;

        // Two apps in one process, as two test classes running in parallel are: the second saves its tenant 2 while the
        // first holds its own tenant 2, read from another database.
        var first = Task.Run(async () =>
        {
            await using var database = await StartAsync();
            await SeedAsync(database, NumberShop.Open(2, "A"));
            using (TenantInFlight.Use(2))
            {
                _ = CurrentRows.Tenant<NumberShopRead>();
                _queries.Reset();
                firstHasRead.SetResult();
                await secondHasSaved.Task;
                _ = CurrentRows.Tenant<NumberShopRead>();
            }

            return _queries.Total;
        }, cancellationToken);
        var second = Task.Run(async () =>
        {
            await using var database = await TestDatabase.Start(o => o.UseSqlite(other.ConnectionString));
            await SeedAsync(database, NumberShop.Open(2, "B"));
            await firstHasRead.Task;
            try
            {
                using (TenantInFlight.Use(2))
                {
                    var shop = (await NumberShop.Find(2, cancellationToken))!;
                    shop.Rename("B2");
                    await shop.Save(cancellationToken: cancellationToken);
                }
            }
            finally
            {
                secondHasSaved.SetResult();
            }
        }, cancellationToken);
        var queriesAfterTheOtherSave = await first;
        await second;

        Assert.Equal(0, queriesAfterTheOtherSave);
    }

    private static void UseTenant<TAggregate, [DynamicallyAccessedMembers(DataTrimming.Entity)] TRead, TKey>(
        Func<TKey, System.Linq.Expressions.Expression<Func<TRead, bool>>> byKey, Func<TRead, TKey> keyOf)
        where TRead : class, IReadModel =>
        CurrentRows.Use(new CurrentRow<TRead, TKey>(CurrentRowKind.Tenant, typeof(TAggregate), byKey, keyOf));

    private static async Task SeedAsync(TestDatabase database, params object[] rows)
    {
        database.Context.AddRange(rows);
        await database.Context.SaveChangesAsync(TestContext.Current.CancellationToken);
        database.Context.ChangeTracker.Clear();
    }

    private Task<TestDatabase> StartAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString).AddInterceptors(_queries));

    private sealed class QueryCounter : DbCommandInterceptor
    {
        private int _sync;
        private int _async;

        public int Sync => Volatile.Read(ref _sync);

        public int Async => Volatile.Read(ref _async);

        public int Total => Sync + Async;

        public void Reset()
        {
            Volatile.Write(ref _sync, 0);
            Volatile.Write(ref _async, 0);
        }

        public override InterceptionResult<DbDataReader> ReaderExecuting(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result)
        {
            Interlocked.Increment(ref _sync);
            return base.ReaderExecuting(command, eventData, result);
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref _async);
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }
}
