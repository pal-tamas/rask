// No token is passed: Rask.Testing's hook makes the test's own the ambient one, which every call here uses.
#pragma warning disable xUnit1051
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Rask.Core;
using Rask.Testing.Fixture.Stands;

namespace Rask.Testing.Database.Tests;

/// <summary>The companies by name, as a list page reads them, and a button that founds one.</summary>
public sealed partial class CompaniesPage : Component
{
    private Query<List<string>> Names => Query(() => Company.OrderBy(c => c.Name).Select(c => c.Name));

    protected override Component? Render() =>
    [
        P[$"Companies: {string.Join(", ", Names.Data ?? [])}."],
        Button.OnClick(Found)["Found"]
    ];

    private static Task Found() => Company.Named("Founded").Save();
}

/// <summary>A list that reads nothing until the page has worked out, after its first render, what it is about.</summary>
public sealed partial class CompaniesOfAKindPage : Component
{
    private Kind? _kind;

    private Query<List<string>> Names => Query(() => Read());

    protected override async Task OnUpdated()
    {
        await Task.Yield();
        _kind = new Kind("A");
    }

    protected override Component? Render() =>
    [
        P[$"{_kind?.Letter}: {string.Join(", ", Names.Data ?? [])}."],
        Button.OnClick(() => _kind = new Kind(_kind!.Letter == "A" ? "B" : "A"))["Other"]
    ];

    private async Task<List<string>> Read()
    {
        if (_kind is null)
        {
            return [];
        }

        var letter = _kind.Letter;
        return await Company.Where(c => c.Name.StartsWith(letter)).OrderBy(c => c.Name).Select(c => c.Name);
    }

    private sealed record Kind(string Letter);
}

/// <summary>A list of what stands under an aggregate, read by itself: the aggregate is not named in the read.</summary>
public sealed partial class BadgesPage : Component
{
    private Query<List<string>> Badges => Query(() => KeeperBadge.OrderBy(b => b.Note).Select(b => b.Note));

    protected override Component? Render() => P[$"Badges: {string.Join(", ", Badges.Data ?? [])}."];
}

// A save reads again the pages of the database it wrote: every page of the same test, and never one of a test beside it.
public sealed partial class PagesSideBySideTests : ComponentTest
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_page_is_not_read_again_by_what_another_test_saves()
    {
        await using var database = await TestDatabase.Start<StandsContext>();
        await Company.Named("Acme").Save();
        var page = Render(CompaniesPage);
        await page.Settled();
        await RenamedUntold(database, "Renamed");

        await AnotherTestSaves();
        await page.Settled();

        Assert.Contains("Companies: Acme.", page.Html);
    }

    [Fact]
    public async Task A_save_on_one_page_is_on_another_page_of_the_same_test()
    {
        await using var database = await TestDatabase.Start<StandsContext>();
        var saving = Render(CompaniesPage);
        var beside = Render(CompaniesPage);
        await saving.Settled();
        await beside.Settled();

        await saving.On("button").Click();
        await saving.Settled();
        await beside.Settled();

        Assert.Contains("Companies: Founded.", saving.Html);
        Assert.Contains("Companies: Founded.", beside.Html);
    }

    // A save tells the pages of the aggregate it wrote; the rows of an entity under it are that aggregate's.
    [Fact]
    public async Task A_page_that_reads_an_aggregates_entities_on_their_own_shows_what_a_save_of_the_aggregate_wrote()
    {
        await using var database = await TestDatabase.Start<StandsContext>();
        using var tenant = TenantInFlight.Use(Guid.NewGuid());
        var ada = await Keeper.Open("Ada", Ct);
        var page = Render(BadgesPage);
        await page.Settled();

        await Keeper.Take(ada.Id, "C-1", DateTime.UnixEpoch, null, "Oak", Ct);
        await page.Settled();
        Assert.Contains("Badges: Oak.", page.Html);

        await Keeper.Annotate(ada.Id, "C-1", "Ash", Ct);
        await page.Settled();
        Assert.Contains("Badges: Ash.", page.Html);
    }

    // The query's answer hung on a member that was null at first, then on another value: it is followed under each.
    [Fact]
    public async Task A_query_is_followed_after_the_values_it_reads_by_have_changed()
    {
        await using var database = await TestDatabase.Start<StandsContext>();
        var page = Render(CompaniesOfAKindPage);
        await page.Settled();

        await Company.Named("Acme").Save();
        await page.Settled();
        Assert.Contains("A: Acme.", page.Html);

        await page.On("button").Click();
        await page.Settled();
        Assert.Contains("B: .", page.Html);
        await Company.Named("Birch").Save();
        await page.Settled();
        Assert.Contains("B: Birch.", page.Html);

        await page.On("button").Click();
        await page.Settled();
        await Company.Named("Ash").Save();
        await page.Settled();
        Assert.Contains("A: Acme, Ash.", page.Html);
    }

    [Fact]
    public async Task A_save_the_test_makes_through_its_own_context_is_on_its_page()
    {
        await using var database = await TestDatabase.Start<StandsContext>();
        var page = Render(CompaniesPage);
        await page.Settled();

        database.Context.Add(Company.Named("Seeded"));
        await database.Context.SaveChangesAsync(Ct);
        await page.Settled();

        Assert.Contains("Companies: Seeded.", page.Html);
    }

    [Fact]
    public async Task A_page_on_a_database_bound_by_hand_hears_its_saves()
    {
        await using var database = await Task.Run(async () => await TestDatabase.Start<StandsContext>(), Ct);
        using var bound = database.Bind();
        var page = Render(CompaniesPage);
        await page.Settled();

        await Company.Named("Bound").Save();
        await page.Settled();

        Assert.Contains("Companies: Bound.", page.Html);
    }

    // The app's own context over a container, as Db.Use(app.Services) binds it: another test's save stays away, its own arrives.
    [Fact]
    public async Task A_page_on_the_app_s_services_hears_its_own_saves_and_not_another_test_s()
    {
        await using var schema = await Task.Run(async () => await TestDatabase.Start<StandsContext>(), Ct);
        await using var app = AppOver(schema);
        using var bound = Db.Use(app);
        await Company.Named("Acme").Save();
        var page = Render(CompaniesPage);
        await page.Settled();
        await RenamedUntold(schema, "Renamed");

        await AnotherTestSaves();
        await page.Settled();
        var beside = page.Html;
        await Company.Named("Own").Save();
        await page.Settled();

        Assert.Contains("Companies: Acme.", beside);
        Assert.Contains("Companies: Own, Renamed.", page.Html);
    }

    // A test beside this one: an async method, so the database it binds is gone from the flow once it returns.
    private static async Task AnotherTestSaves()
    {
        await using var database = await TestDatabase.Start<StandsContext>();
        var page = Render(CompaniesPage);
        await page.Settled();

        await page.On("button").Click();
        await page.Settled();

        Assert.Contains("Companies: Founded.", page.Html);
    }

    // The database's row changed where no save tells of it, so only a page that reads again shows it.
    private static Task RenamedUntold(TestDatabase database, string name) =>
        database.Context.Database.ExecuteSqlAsync($"UPDATE companies SET name = {name}", Ct);

    private static ServiceProvider AppOver(TestDatabase<StandsContext> schema)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddRaskEvents();
        services.AddRaskData<StandsContext>();
        services.AddSingleton<IDbContextFactory<StandsContext>>(app => new Contexts(schema, app));
        services.AddSingleton<IDbContextFactory<RaskReadDbContext>>(new Reads(schema));
        return services.BuildServiceProvider();
    }

    private sealed class Reads(TestDatabase schema) : IDbContextFactory<RaskReadDbContext>
    {
        public RaskReadDbContext CreateDbContext() => schema.OpenRead();
    }

    private sealed class Contexts(TestDatabase<StandsContext> schema, IServiceProvider services) : IDbContextFactory<StandsContext>
    {
        public StandsContext CreateDbContext() =>
            new(schema.Options<StandsContext>().AddInterceptors(
                services.GetServices<Microsoft.EntityFrameworkCore.Diagnostics.ISaveChangesInterceptor>()).Options);
    }
}
