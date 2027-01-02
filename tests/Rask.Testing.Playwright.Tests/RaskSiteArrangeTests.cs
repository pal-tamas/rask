using Rask.Testing.Fixture.Stands;

namespace Rask.Testing.Playwright.Tests;

public sealed class RaskSiteArrangeTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_site_arranges_its_data_once_the_app_answers_on_the_database_the_app_runs_on()
    {
        await using var site = new ArrangingSite();

        await site.Start();
        await site.Start();

        Assert.Equal(1, site.Arranged);
        Assert.True(site.AnsweredFirst);
        Assert.True(site.Connected);
        Assert.True(File.Exists(Path.Combine(site.Folder, "app.db")));
    }

    [Fact]
    public async Task A_site_opens_the_database_its_environment_names_for_the_app()
    {
        var elsewhere = Path.Combine(Path.GetTempPath(), $"rask-arranged-{Guid.NewGuid():N}.db");
        await using var site = new RaskSite<Program>();
        site.Environment["Rask__ConnectionStrings__App"] = $"Data Source={elsewhere}";

        var connected = await Connects(site);

        Assert.True(connected);
        Assert.True(File.Exists(elsewhere));
        Assert.False(File.Exists(Path.Combine(site.Folder, "app.db")));
        File.Delete(elsewhere);
    }

    private static async Task<bool> Connects(RaskSite site)
    {
        await using var database = await site.Database<StandsContext>();
        return await database.Context.Database.CanConnectAsync(Ct);
    }

    // What a site of an app's own does: its data written before the first page, through the app's database.
    private sealed class ArrangingSite : RaskSite<Program>
    {
        public int Arranged { get; private set; }

        public bool AnsweredFirst { get; private set; }

        public bool Connected { get; private set; }

        protected override async Task Arrange()
        {
            Arranged++;
            AnsweredFirst = Address.IsLoopback;
            await using var database = await Database<StandsContext>();
            Connected = await database.Context.Database.CanConnectAsync();
        }
    }
}
