using Microsoft.EntityFrameworkCore;

namespace Rask.Data.Tests;

// The create openers run as entries: the draft mapped (or the aggregate built), the before run on it, saved in one
// transaction and handed back saved; the flattened Create builds the request and goes through the opener; New maps and
// saves nothing; a refusal saves nothing.
public sealed class OpenerWriteTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_draft_opener_maps_the_request_runs_its_before_and_hands_back_the_saved_aggregate()
    {
        await using var database = await StartDatabaseAsync();

        var felucca = await Felucca.Create(new Felucca.CreateRequest { Name = "Swift" });

        var stored = await database.Load<Felucca>(felucca.Id, Token);
        Assert.Equal(("Swift", "before"), (stored!.Name, stored.Author));
        Assert.Equal(felucca.Version, stored.Version);
    }

    [Fact]
    public async Task A_draft_opener_awaits_an_async_before_inside_the_write()
    {
        await using var database = await StartDatabaseAsync();

        var felucca = await Felucca.Launch(new Felucca.CreateRequest { Name = "Heron" });

        var stored = await database.Load<Felucca>(felucca.Id, Token);
        Assert.Equal(("Heron", "awaited"), (stored!.Name, stored.Author));
    }

    [Fact]
    public async Task A_build_opener_saves_what_it_builds_sync_or_awaited()
    {
        await using var database = await StartDatabaseAsync();

        var laid = await Felucca.Lay("Laid");
        var fetched = await Felucca.Fetch("Fetched");

        Assert.Equal(("Laid", "built"), ((await database.Load<Felucca>(laid.Id, Token))!.Name, laid.Author));
        Assert.Equal(("Fetched", "fetched"), ((await database.Load<Felucca>(fetched.Id, Token))!.Name, fetched.Author));
    }

    [Fact]
    public async Task The_flattened_Create_builds_the_request_and_goes_through_the_opener()
    {
        await using var database = await StartDatabaseAsync();

        var felucca = await Felucca.Create("Plain", cancellationToken: Token);

        var stored = await database.Load<Felucca>(felucca.Id, Token);
        Assert.Equal(("Plain", "before"), (stored!.Name, stored.Author));
    }

    [Fact]
    public async Task A_refused_draft_saves_nothing_and_names_the_member()
    {
        await using var database = await StartDatabaseAsync();

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(
            () => Felucca.Create(new Felucca.CreateRequest { Name = "A name far too long" }));

        Assert.Contains(refused.Failures, static f => f.Fields.Contains("Name"));
        Assert.Empty(await database.Context.Set<Felucca>().ToListAsync(Token));
    }

    [Fact]
    public async Task New_maps_the_request_and_saves_nothing_until_Save()
    {
        await using var database = await StartDatabaseAsync();
        var felucca = Felucca.New("Fresh");

        var before = await database.Context.Set<Felucca>().CountAsync(Token);
        await felucca.Save(cancellationToken: Token);

        Assert.Equal(0, before);
        Assert.Equal("Fresh", (await database.Load<Felucca>(felucca.Id, Token))!.Name);
    }

    [Fact]
    public async Task The_dry_run_of_a_build_opener_runs_it_and_saves_nothing()
    {
        await using var database = await StartDatabaseAsync();

        var failures = await Felucca.DryRunLay("A name far too long", Token);
        var clean = await Felucca.DryRunLay("Fine", Token);

        Assert.Contains(failures, static f => f.Fields.Contains("Name"));
        Assert.Empty(clean);
        Assert.Empty(await database.Context.Set<Felucca>().ToListAsync(Token));
    }

    private Task<TestDatabase> StartDatabaseAsync() => TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));
}
