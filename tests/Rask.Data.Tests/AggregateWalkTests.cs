using Microsoft.EntityFrameworkCore;

namespace Rask.Data.Tests;

/// <summary>
///     <c>await foreach (var x in X.Where(…))</c>: the aggregates a read-face query matches, loaded whole a page at a time
///     in key order, each changed and saved on its own — Rails' <c>find_each</c>, Laravel's <c>chunkById</c>.
/// </summary>
public sealed class AggregateWalkTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();
    private readonly SqlCommandLog _log = new();
    private readonly Guid _acme = Guid.NewGuid();
    private readonly Guid _globex = Guid.NewGuid();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _sqlite.Dispose();

    [Fact]
    public async Task A_loop_over_1200_rows_reads_three_pages_and_saves_each_aggregate_in_the_tenant_in_flight()
    {
        await using var database = await StartAsync();
        await LedgersAsync(database, _acme, 1200);
        await LedgersAsync(database, _globex, 7);
        var seen = new HashSet<Guid>();

        using (TenantInFlight.Use(_acme))
        {
            _log.Clear();
            await foreach (var ledger in Ledger.Where(l => l.Reference.StartsWith("A")))
            {
                seen.Add(ledger.Id);
                ledger.Add("walked");
                await ledger.Save(cancellationToken: Token);
            }
        }

        Assert.Equal(1200, seen.Count);
        Assert.Equal(3, Pages());
        using (TenantInFlight.Use(_acme))
        {
            Assert.Equal(1200, await database.Context.Set<Ledger>().CountAsync(l => l.Entries.Count == 1, Token));
        }

        using (TenantInFlight.Use(_globex))
        {
            Assert.Equal(7, await database.Context.Set<Ledger>().CountAsync(l => l.Entries.Count == 0, Token));
        }
    }

    [Fact]
    public async Task A_row_the_loop_moves_out_of_the_query_is_neither_skipped_nor_visited_twice()
    {
        await using var database = await StartAsync();
        await FirkinsAsync("A", 25);
        var seen = new List<int>();

        await foreach (var firkin in Firkin.Where(f => f.Shelf == "A").InPagesOf(10))
        {
            seen.Add(firkin.Id);
            firkin.MoveTo("B");
            await firkin.Save(cancellationToken: Token);
        }

        Assert.Equal(25, seen.Distinct().Count());
        Assert.Equal(25, seen.Count);
        Assert.Equal(25, await database.Context.Set<Firkin>().CountAsync(f => f.Shelf == "B", Token));
    }

    [Fact]
    public async Task A_generated_operation_called_in_the_loop_saves_its_aggregate_in_a_transaction_of_its_own()
    {
        await using var database = await StartAsync();
        await FirkinsAsync("A", 6);
        using var saves = Db.Record();

        await foreach (var firkin in Firkin.Where(f => f.Shelf == "A").InPagesOf(4))
        {
            await Firkin.MoveTo(firkin.Id, firkin.Version, "B", cancellationToken: Token);
        }

        Assert.Equal(6, saves.Transactions.Count);
        saves.EachWroteOneAggregate();
        Assert.Equal(6, await database.Context.Set<Firkin>().CountAsync(f => f.Shelf == "B", Token));
    }

    [Fact]
    public async Task A_typed_id_is_walked_by_its_key_page_after_page()
    {
        await using var database = await StartAsync();
        foreach (var name in new[] { "Jan", "Feb", "Mar", "Apr", "May" })
        {
            await GeneratedModelWrites.Create(TallyPeriod.Open(name), cancellationToken: Token);
        }

        var seen = new List<string>();

        await foreach (var period in TallyPeriod.Where(p => !p.Closed).InPagesOf(2))
        {
            seen.Add(period.Name);
            period.Close();
            await period.Save(cancellationToken: Token);
        }

        Assert.Equal(["Jan", "Feb", "Mar", "Apr", "May"], seen);
        Assert.Equal(5, await database.Context.Set<TallyPeriod>().CountAsync(p => p.Closed, Token));
    }

    [Fact]
    public async Task Cancelling_the_walk_stops_it_before_the_next_aggregate()
    {
        await using var database = await StartAsync();
        await FirkinsAsync("A", 10);
        using var stop = new CancellationTokenSource();
        var walked = 0;

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var firkin in Firkin.Where(f => f.Shelf == "A").WithCancellation(stop.Token))
            {
                firkin.Restock(99);
                await firkin.Save(cancellationToken: Token);
                if (++walked == 3)
                {
                    await stop.CancelAsync();
                }
            }
        });

        Assert.Equal(3, walked);
        Assert.Equal(3, await database.Context.Set<Firkin>().CountAsync(f => f.Units == 99, Token));
    }

    [Fact]
    public async Task A_tenant_scoped_walk_with_no_tenant_resolved_is_refused()
    {
        await using var database = await StartAsync();

        var refused = await Assert.ThrowsAnyAsync<InvalidOperationException>(async () =>
        {
            await foreach (var ledger in Ledger.All)
            {
                Assert.Fail($"{ledger.Id} was walked with no tenant.");
            }
        });

        Assert.NotNull(refused);
    }

    [Fact]
    public async Task A_page_size_outside_one_to_ten_thousand_is_refused()
    {
        await using var database = await StartAsync();

        var refused = Assert.Throws<ArgumentOutOfRangeException>(() => Firkin.All.InPagesOf(0));

        Assert.Equal("size", refused.ParamName);
    }

    [Fact]
    public async Task ForEach_reads_three_pages_for_1200_rows_and_saves_each_aggregate_in_the_tenant_in_flight()
    {
        await using var database = await StartAsync();
        await LedgersAsync(database, _acme, 1200);
        await LedgersAsync(database, _globex, 7);
        _log.Clear();

        using (TenantInFlight.Use(_acme))
        {
            await Ledger.Where(l => l.Reference.StartsWith("A")).ForEach(l => l.Add("walked"));
        }

        Assert.Equal(3, Pages());
        using (TenantInFlight.Use(_acme))
        {
            Assert.Equal(1200, await database.Context.Set<Ledger>().CountAsync(l => l.Entries.Count == 1, Token));
        }

        using (TenantInFlight.Use(_globex))
        {
            Assert.Equal(7, await database.Context.Set<Ledger>().CountAsync(l => l.Entries.Count == 0, Token));
        }
    }

    [Fact]
    public async Task ForEach_awaits_each_step_in_key_order_before_handing_out_the_next()
    {
        await using var database = await StartAsync();
        await FirkinsAsync("A", 12);
        var order = new List<int>();
        var running = 0;
        var overlapped = false;

        await Firkin.Where(f => f.Shelf == "A").InPagesOf(5).ForEach(async f =>
        {
            overlapped |= Interlocked.Increment(ref running) > 1;
            await Task.Yield();
            order.Add(f.Id);
            f.MoveTo("B");
            Interlocked.Decrement(ref running);
        });

        Assert.False(overlapped);
        Assert.Equal(12, order.Count);
        Assert.Equal(order.Order().ToList(), order);
        Assert.Equal(12, await database.Context.Set<Firkin>().CountAsync(f => f.Shelf == "B", Token));
    }

    [Fact]
    public async Task ForEach_saves_each_aggregate_once_and_a_refusal_keeps_the_ones_before_it()
    {
        await using var database = await StartAsync();
        await FirkinsAsync("A", 5);
        var before = await VersionsAsync(database);

        await Assert.ThrowsAnyAsync<UnprocessableContent>(() =>
            Firkin.Where(f => f.Shelf == "A").ForEach(f => f.Restock(f.Label == "A3" ? -1 : 50)));

        Assert.Equal([50, 50, 50, 3, 4], await database.Context.Set<Firkin>().AsNoTracking().OrderBy(f => f.Id).Select(f => f.Units).ToListAsync(Token));
        Assert.Equal([1, 1, 1, 0, 0], (await VersionsAsync(database)).Zip(before, static (after, read) => after - read));
    }

    [Fact]
    public async Task ForEach_stops_between_two_aggregates_when_the_work_in_progress_is_cancelled()
    {
        await using var database = await StartAsync();
        await FirkinsAsync("A", 10);
        using var stop = new CancellationTokenSource();
        using var work = Ambient.Enter(stop.Token);
        var walked = 0;

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Firkin.Where(f => f.Shelf == "A").ForEach(async f =>
        {
            f.Restock(99);
            if (++walked == 3)
            {
                await stop.CancelAsync();
            }
        }));

        Assert.Equal(3, walked);
        Assert.Equal(2, await database.Context.Set<Firkin>().CountAsync(f => f.Units == 99, Token));
    }

    private static async Task<List<int>> VersionsAsync(TestDatabase database) =>
        [.. (await database.Context.Set<Firkin>().AsNoTracking().OrderBy(f => f.Id).Select(f => f.Version).ToListAsync(Token)).Select(static v => v.Value)];

    private int Pages() => _log.Texts.Count(t => t.Contains(GeneratedAggregatePages.PageTag, StringComparison.Ordinal));

    // Setup through the test's own context: one save of many aggregates is a seed, not a write of the domain.
    private static async Task LedgersAsync(TestDatabase database, Guid tenant, int count)
    {
        using (TenantInFlight.Use(tenant))
        {
            database.Context.AddRange(Enumerable.Range(0, count).Select(static i => Ledger.For($"A{i:D4}")));
            await database.Context.SaveChangesAsync(Token);
            database.Context.ChangeTracker.Clear();
        }
    }

    private static async Task FirkinsAsync(string shelf, int count)
    {
        for (var i = 0; i < count; i++)
        {
            await GeneratedModelWrites.Create(Firkin.On(shelf, $"{shelf}{i}", i), cancellationToken: Token);
        }
    }

    private Task<TestDatabase> StartAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString).AddInterceptors(_log), cancellationToken: Token);
}
