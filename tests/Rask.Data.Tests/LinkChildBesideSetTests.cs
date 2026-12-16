using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Rask.Data.Tests.Filters;
using Rask.Data.Tests.Fuel;

namespace Rask.Data.Tests;

/// <summary>
///     A hand-written link child, as Eszaf writes one (its own table, a <c>Restrict</c> key to the card, the owner's
///     <c>ClientCascade</c>), beside a <c>ReferencesMany</c> of the same target on the same aggregate: both saved, loaded and
///     set through the aggregate's generated <c>Create</c> and <c>Update</c>, neither touching the other.
/// </summary>
public sealed class LinkChildBesideSetTests : IAsyncLifetime
{
    private readonly InMemorySqlite _sqlite = new();
    private readonly ServiceProvider _app;
    private readonly IDisposable _db;
    private FilterCardId[] _cards = [];

    public LinkChildBesideSetTests()
    {
        var connection = _sqlite.ConnectionString;
        var services = new ServiceCollection();
        services.AddRaskCqrs();
        services.AddRaskData<FuelContext>();
        services.AddDbContextFactory<FuelContext>((sp, o) => o
            .UseSqlite(connection)
            .AddInterceptors(sp.GetServices<ISaveChangesInterceptor>()));
        services.AddDbContextFactory<RaskReadDbContext>(o => o.UseSqlite(connection));

        _app = services.BuildServiceProvider(validateScopes: true);
        _db = Db.Use(_app);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await using var context = await OpenAsync();
        await context.Database.EnsureCreatedAsync(Ct);

        var cards = new List<FilterCardId>();
        foreach (var code in new[] { "A", "B", "C", "D" })
        {
            cards.Add((await FilterCard.Create(code, Ct)).Id);
        }

        _cards = [.. cards];
    }

    public async ValueTask DisposeAsync()
    {
        _db.Dispose();
        await _app.DisposeAsync();
        _sqlite.Dispose();
    }

    [Fact]
    public async Task The_link_child_keeps_its_own_delete_rule_and_the_set_keeps_Rask_s()
    {
        await using var context = await OpenAsync();

        var link = context.Model.FindEntityType(typeof(FilterReportCard))!;
        var owner = Assert.Single(link.GetForeignKeys(), static k => k.PrincipalEntityType.ClrType == typeof(FilterReport));
        var card = Assert.Single(link.GetForeignKeys(), static k => k.PrincipalEntityType.ClrType == typeof(FilterCard));
        var row = Assert.Single(context.Model.GetEntityTypes(), static t => t.ClrType.Name == "__SparesRow");
        var rowOwner = Assert.Single(row.GetForeignKeys(), static k => k.PrincipalEntityType.ClrType == typeof(FilterReport));

        Assert.Equal("FilterReportCardRows", link.GetTableName());
        Assert.Equal(DeleteBehavior.ClientCascade, owner.DeleteBehavior);
        Assert.Equal(DeleteBehavior.Restrict, card.DeleteBehavior);
        Assert.Equal(DeleteBehavior.Cascade, rowOwner.DeleteBehavior);
    }

    [Fact]
    public async Task A_report_created_with_both_lists_saves_and_loads_each()
    {
        var report = await FilterReport.Create("Fleet", cardIds: [_cards[0], _cards[1]], spares: [_cards[2]], cancellationToken: Ct);

        var (links, spares) = await HeldAsync(report.Id);

        Assert.Equal([_cards[0], _cards[1]], links);
        Assert.Equal([_cards[2]], spares);
    }

    [Fact]
    public async Task The_link_child_s_ids_set_through_Update_leave_the_set_as_it_was()
    {
        var report = await FilterReport.Create("Fleet", cardIds: [_cards[0], _cards[1]], spares: [_cards[2]], cancellationToken: Ct);

        await FilterReport.Update(report.Id, "Fleet", cardIds: [_cards[1], _cards[3]], cancellationToken: Ct);

        var (links, spares) = await HeldAsync(report.Id);
        Assert.Equal([_cards[1], _cards[3]], links);
        Assert.Equal([_cards[2]], spares);
    }

    [Fact]
    public async Task The_set_written_through_Update_leaves_the_link_child_as_it_was()
    {
        var report = await FilterReport.Create("Fleet", cardIds: [_cards[0]], spares: [_cards[2]], cancellationToken: Ct);

        await FilterReport.Update(report.Id, "Fleet", spares: [_cards[1], _cards[3]], cancellationToken: Ct);

        var (links, spares) = await HeldAsync(report.Id);
        Assert.Equal([_cards[0]], links);
        Assert.Equal([_cards[1], _cards[3]], spares);
    }

    [Fact]
    public async Task Deleting_the_report_takes_the_link_rows_and_the_set_s_rows_and_leaves_the_cards()
    {
        var report = await FilterReport.Create("Fleet", cardIds: [_cards[0], _cards[1]], spares: [_cards[2]], cancellationToken: Ct);
        await using (var context = await OpenAsync())
        {
            context.Remove(await context.Set<FilterReport>().Include(r => r.Cards).SingleAsync(r => r.Id == report.Id, Ct));
            await context.SaveChangesAsync(Ct);
        }

        await using var read = await OpenAsync();
        Assert.Equal(0, await read.Set<FilterReportCard>().CountAsync(Ct));
        Assert.Equal(0, await read.Set<FilterReport>().CountAsync(Ct));
        Assert.Equal(4, await read.Set<FilterCard>().CountAsync(Ct));
    }

    private async Task<(List<FilterCardId> Links, List<FilterCardId> Spares)> HeldAsync(int id)
    {
        await using var context = await OpenAsync();
        var report = await context.Set<FilterReport>()
            .Include(r => r.Cards).Include("__SparesRows")
            .SingleAsync(r => r.Id == id, Ct);
        return ([.. report.Cards.Select(static c => c.FilterCardId).OrderBy(static c => c.Value)],
                [.. report.Spares.Select(static s => s.Id).OrderBy(static s => s.Value)]);
    }

    private async Task<FuelContext> OpenAsync() =>
        await _app.GetRequiredService<IDbContextFactory<FuelContext>>().CreateDbContextAsync(Ct);
}
