using Microsoft.EntityFrameworkCore;

namespace Rask.Data.Tests;

/// <summary>
///     The generated <c>X.CreateOrUpdate(key…, create, update)</c> and <c>X.FindOrCreate(key…, create)</c>: the aggregate a
///     unique key finds — changed through its own method and saved, or handed back as stored — or a new one built by its
///     factory and saved; a caller that loses the race to create it gets the row that won.
/// </summary>
public sealed class CreateOrUpdateTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();
    private readonly Guid _acme = Guid.NewGuid();
    private readonly Guid _globex = Guid.NewGuid();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _sqlite.Dispose();

    [Fact]
    public async Task A_key_no_row_has_is_created_through_the_factory_and_the_update_does_not_run()
    {
        await using var database = await StartAsync();
        using var tenant = TenantInFlight.Use(_acme);
        var updated = false;

        var (puncheon, created) = await Puncheon.CreateOrUpdate(PuncheonSource.Depot, "T-1",
            create: () => Puncheon.Taken(PuncheonSource.Depot, "T-1", "Oak"), update: _ => updated = true, Token);

        Assert.True(created);
        Assert.False(updated);
        Assert.Equal("Oak", (await Puncheon.Find(puncheon.Id, Token)).Name);
    }

    [Fact]
    public async Task A_key_a_row_has_runs_the_update_on_it_and_saves_and_the_factory_is_not_called()
    {
        await using var database = await StartAsync();
        using var tenant = TenantInFlight.Use(_acme);
        var (first, _) = await Puncheon.CreateOrUpdate(PuncheonSource.Depot, "T-1",
            create: () => Puncheon.Taken(PuncheonSource.Depot, "T-1", "Oak"), update: c => c.Refill(1), Token);
        var built = false;

        var (puncheon, created) = await Puncheon.CreateOrUpdate(PuncheonSource.Depot, "T-1", create: () =>
        {
            built = true;
            return Puncheon.Taken(PuncheonSource.Depot, "T-1", "Elm");
        }, update: async c =>
        {
            await Task.Yield();
            c.Refill(40);
        }, Token);

        Assert.False(created);
        Assert.False(built);
        var stored = await Puncheon.Find(first.Id, Token);
        Assert.Equal((first.Id, "Oak", 40), (puncheon.Id, stored.Name, stored.Litres));
    }

    [Fact]
    public async Task A_filtered_key_leaves_out_the_rows_its_index_does_not_hold()
    {
        await using var database = await StartAsync();
        using var tenant = TenantInFlight.Use(_acme);
        var (retired, _) = await Puncheon.CreateOrUpdate(PuncheonSource.Port, "M-1",
            create: () => Puncheon.Taken(PuncheonSource.Port, "M-1", "Old"), update: _ => { }, Token);
        await Puncheon.Update(retired.Id, c => c.Retire(), cancellationToken: Token);

        var (puncheon, created) = await Puncheon.CreateOrUpdate(PuncheonSource.Port, "M-1",
            create: () => Puncheon.Taken(PuncheonSource.Port, "M-1", "New"), update: c => c.Refill(5), Token);

        Assert.True(created);
        Assert.NotEqual(retired.Id, puncheon.Id);
        Assert.Equal(0, (await Puncheon.Find(retired.Id, Token)).Litres);
    }

    [Fact]
    public async Task A_tenant_finds_only_its_own_row_and_creates_one_where_only_another_has_the_key()
    {
        await using var database = await StartAsync();
        Puncheon acme;
        using (TenantInFlight.Use(_acme))
        {
            (acme, _) = await Puncheon.CreateOrUpdate(PuncheonSource.Depot, "T-1",
                create: () => Puncheon.Taken(PuncheonSource.Depot, "T-1", "Acme's"), update: _ => { }, Token);
        }

        bool first, again;
        using (TenantInFlight.Use(_globex))
        {
            (_, first) = await Puncheon.CreateOrUpdate(PuncheonSource.Depot, "T-1",
                create: () => Puncheon.Taken(PuncheonSource.Depot, "T-1", "Globex's"), update: c => c.Refill(9), Token);
            (_, again) = await Puncheon.CreateOrUpdate(PuncheonSource.Depot, "T-1",
                create: () => Puncheon.Taken(PuncheonSource.Depot, "T-1", "Globex's"), update: c => c.Refill(9), Token);
        }

        Assert.Equal((true, false), (first, again));
        Assert.Equal(2, await database.Context.Set<Puncheon>().IgnoreQueryFilters().CountAsync(Token));
        Assert.Equal(0, await database.Context.Set<Puncheon>().IgnoreQueryFilters().Where(c => c.Id == acme.Id).Select(c => c.Litres).SingleAsync(Token));
    }

    [Fact]
    public async Task A_caller_that_loses_the_race_to_create_runs_its_update_once_on_the_row_that_won()
    {
        await using var database = await StartAsync();
        using var tenant = TenantInFlight.Use(_acme);
        Puncheon? rival = null;
        var updates = 0;

        var (mine, created) = await Puncheon.CreateOrUpdate(PuncheonSource.Depot, "T-1", create: async () =>
        {
            // Another caller finds none either and saves first, between this one's read and its insert.
            (rival, _) = await Puncheon.CreateOrUpdate(PuncheonSource.Depot, "T-1",
                create: () => Puncheon.Taken(PuncheonSource.Depot, "T-1", "Theirs"), update: _ => { }, Token);
            return Puncheon.Taken(PuncheonSource.Depot, "T-1", "Mine");
        }, update: c =>
        {
            updates++;
            c.Refill(7);
        }, Token);

        Assert.Equal((false, 1, rival!.Id), (created, updates, mine.Id));
        var stored = await Puncheon.Find(mine.Id, Token);
        Assert.Equal(("Theirs", 7), (stored.Name, stored.Litres));
        Assert.Equal(1, await database.Context.Set<Puncheon>().IgnoreQueryFilters().CountAsync(Token));
    }

    [Fact]
    public async Task Find_or_create_hands_back_the_row_the_key_finds_as_stored_and_writes_nothing()
    {
        await using var database = await StartAsync();
        using var tenant = TenantInFlight.Use(_acme);
        var (made, madeNow) = await Puncheon.FindOrCreate(PuncheonSource.Depot, "T-1", create: () => Puncheon.Taken(PuncheonSource.Depot, "T-1", "Oak"), Token);

        var (found, created) = await Puncheon.FindOrCreate(PuncheonSource.Depot, "T-1", create: () => Puncheon.Taken(PuncheonSource.Depot, "T-1", "Elm"), Token);

        Assert.Equal((true, false), (madeNow, created));
        Assert.Equal((made.Id, "Oak", made.Version), (found.Id, found.Name, found.Version));
        Assert.Equal(1, await database.Context.Set<Puncheon>().IgnoreQueryFilters().CountAsync(Token));
    }

    [Fact]
    public async Task An_archived_row_keeps_its_key_so_its_update_is_refused_and_nothing_is_created()
    {
        await using var database = await StartAsync();
        using var tenant = TenantInFlight.Use(_acme);
        var (archived, _) = await Puncheon.CreateOrUpdate(PuncheonSource.Depot, "T-1",
            create: () => Puncheon.Taken(PuncheonSource.Depot, "T-1", "Oak"), update: _ => { }, Token);
        await Puncheon.Archive(archived.Id, archived.Version, Token);
        var built = false;

        var refused = await Assert.ThrowsAsync<Archived>(() => Puncheon.CreateOrUpdate(PuncheonSource.Depot, "T-1", create: () =>
        {
            built = true;
            return Puncheon.Taken(PuncheonSource.Depot, "T-1", "Elm");
        }, update: c => c.Refill(40), Token));

        Assert.NotNull(refused);
        Assert.False(built);
        var stored = await Puncheon.Find(archived.Id, Token);
        Assert.Equal(("Oak", 0, true), (stored.Name, stored.Litres, stored.ArchivedAt is not null));
        Assert.Equal(1, await database.Context.Set<Puncheon>().IgnoreQueryFilters().CountAsync(Token));
    }

    [Fact]
    public async Task Find_or_create_hands_back_an_archived_row_its_key_finds_as_stored()
    {
        await using var database = await StartAsync();
        using var tenant = TenantInFlight.Use(_acme);
        var (made, _) = await Puncheon.FindOrCreate(PuncheonSource.Depot, "T-1", create: () => Puncheon.Taken(PuncheonSource.Depot, "T-1", "Oak"), Token);
        await Puncheon.Archive(made.Id, made.Version, Token);

        var (found, created) = await Puncheon.FindOrCreate(PuncheonSource.Depot, "T-1", create: () => Puncheon.Taken(PuncheonSource.Depot, "T-1", "Elm"), Token);

        Assert.Equal((false, made.Id, true), (created, found.Id, found.ArchivedAt is not null));
        Assert.Equal(1, await database.Context.Set<Puncheon>().IgnoreQueryFilters().CountAsync(Token));
    }

    [Fact]
    public async Task Find_or_create_makes_a_new_one_past_a_row_the_filtered_key_leaves_out()
    {
        await using var database = await StartAsync();
        using var tenant = TenantInFlight.Use(_acme);
        var (retired, _) = await Puncheon.FindOrCreate(PuncheonSource.Port, "M-1", create: () => Puncheon.Taken(PuncheonSource.Port, "M-1", "Old"), Token);
        await Puncheon.Update(retired.Id, c => c.Retire(), cancellationToken: Token);

        var (puncheon, created) = await Puncheon.FindOrCreate(PuncheonSource.Port, "M-1", create: async () =>
        {
            await Task.Yield();
            return Puncheon.Taken(PuncheonSource.Port, "M-1", "New");
        }, Token);

        Assert.True(created);
        Assert.NotEqual(retired.Id, puncheon.Id);
    }

    [Fact]
    public async Task Find_or_create_hands_a_caller_that_loses_the_race_the_row_that_won()
    {
        await using var database = await StartAsync();
        using var tenant = TenantInFlight.Use(_acme);
        Puncheon? rival = null;

        var (mine, created) = await Puncheon.FindOrCreate(PuncheonSource.Depot, "T-1", create: async () =>
        {
            (rival, _) = await Puncheon.FindOrCreate(PuncheonSource.Depot, "T-1", create: () => Puncheon.Taken(PuncheonSource.Depot, "T-1", "Theirs"), Token);
            return Puncheon.Taken(PuncheonSource.Depot, "T-1", "Mine");
        }, Token);

        Assert.Equal((false, rival!.Id, "Theirs"), (created, mine.Id, mine.Name));
        Assert.Equal(1, await database.Context.Set<Puncheon>().IgnoreQueryFilters().CountAsync(Token));
    }

    private Task<TestDatabase> StartAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString), cancellationToken: Token);
}
