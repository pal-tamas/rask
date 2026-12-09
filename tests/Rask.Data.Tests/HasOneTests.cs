using Microsoft.EntityFrameworkCore;
using Rask.Data.Tests.Shapes.OneRow;

namespace Rask.Data.Tests;

// HasOne<X> and BelongsToThrough<X, Via>: the one row of another entity that belongs to this one, read on the read face as
// one nullable navigation — direct (a folio's scan, naming the folio) or through a link (a faucet's vat, named by the
// vat's VatFaucet row) — loaded by Include and read in Where, Select and OrderBy as the join it stands for.
public sealed class HasOneTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Include_loads_the_target_through_the_link_and_nothing_where_there_is_none()
    {
        await using var database = await StartDatabaseAsync();
        await SeedVatsAsync();

        var rows = await Faucet.OrderBy(f => f.Number).Include(f => f.Vat);
        var plain = await Faucet.Where(f => f.Number == "1").First(Token);

        Assert.Equal(["Petrol", "Diesel", null], rows.Select(static f => f.Vat?.Name));
        Assert.Null(plain.Vat);
    }

    [Fact]
    public async Task A_query_reads_the_target_through_the_link_in_where_select_and_order_by()
    {
        await using var database = await StartDatabaseAsync();
        await SeedVatsAsync();

        var diesel = await Faucet.Count(f => f.Vat!.Name == "Diesel", Token);
        var unlinked = await Faucet.Count(f => f.Vat == null, Token);
        var names = await Faucet.OrderBy(f => f.Number).Select(f => f.Vat == null ? "-" : f.Vat.Name);
        var ordered = await Faucet.Where(f => f.Vat != null).OrderBy(f => f.Vat!.Name).Select(f => f.Number);

        Assert.Equal((1, 1), (diesel, unlinked));
        Assert.Equal(["Petrol", "Diesel", "-"], names);
        Assert.Equal(["2", "1"], ordered);
    }

    [Fact]
    public async Task A_query_reads_the_target_through_another_navigation_and_in_a_nested_lambda()
    {
        await using var database = await StartDatabaseAsync();
        await SeedVatsAsync();

        var lagoons = await Lagoon.Count(i => i.Faucets.Any(f => f.Vat!.Name == "Diesel"), Token);
        var drawn = await VatFaucet.Where(l => l.Faucet.Vat!.Name == "Petrol").Select(l => l.Faucet.Number);

        Assert.Equal(1, lagoons);
        Assert.Equal(["1"], drawn);
    }

    [Fact]
    public async Task ThenInclude_loads_a_has_one_after_a_collection()
    {
        await using var database = await StartDatabaseAsync();
        await SeedVatsAsync();

        var north = await Lagoon.Where(l => l.Name == "North").Include(l => l.Faucets).ThenInclude(f => f.Vat).First(Token);

        Assert.Equal("1 Petrol, 2 Diesel", string.Join(", ", north.Faucets.Select(f => f.Number + " " + f.Vat?.Name).Order(StringComparer.Ordinal)));
    }

    [Fact]
    public async Task A_has_one_reads_the_one_row_that_names_it()
    {
        await using var database = await StartDatabaseAsync();
        var scanned = Folio.Titled("Deeds");
        var bare = Folio.Titled("Letters");
        await scanned.Save(cancellationToken: Token);
        await bare.Save(cancellationToken: Token);
        await FolioScan.Of(scanned, 12).Save(cancellationToken: Token);

        var loaded = await Folio.OrderBy(f => f.Title).Include(f => f.Scan);
        var pages = await Folio.Where(f => f.Scan != null).Select(f => f.Scan!.Pages);
        var unscanned = await Folio.Where(f => f.Scan == null).Select(f => f.Title);

        Assert.Equal([12, null], loaded.Select(static f => f.Scan?.Pages));
        Assert.Equal([12], pages);
        Assert.Equal(["Letters"], unscanned);
    }

    [Fact]
    public async Task A_has_one_is_no_column_and_nothing_a_save_writes()
    {
        await using var database = await StartDatabaseAsync();
        var folio = Folio.Titled("Deeds");

        await folio.Save(cancellationToken: Token);

        Assert.Null(database.Context.Model.FindEntityType(typeof(Folio))!.FindProperty(nameof(Folio.Scan)));
        Assert.Null(database.Context.Model.FindEntityType(typeof(Faucet))!.FindProperty(nameof(Faucet.Vat)));
    }

    private Task<TestDatabase> StartDatabaseAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));

    // Faucet 1 draws from Petrol, 2 from Diesel, 3 from none.
    private static async Task SeedVatsAsync()
    {
        var north = Lagoon.Named("North", "1", "2");
        var south = Lagoon.Named("South", "3");
        await north.Save(cancellationToken: Token);
        await south.Save(cancellationToken: Token);
        await Vat.Feeding("Petrol", north.Faucets[0]).Save(cancellationToken: Token);
        await Vat.Feeding("Diesel", north.Faucets[1]).Save(cancellationToken: Token);
    }
}
