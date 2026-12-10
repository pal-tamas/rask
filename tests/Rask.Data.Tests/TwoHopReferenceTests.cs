using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Rask.Data.Tests.Shapes.TwoHop;

namespace Rask.Data.Tests;

// A reference two hops away compared with an id on the read path, `Decant.Where(d => d.Spigot.Sluice == sluiceId)` (a
// fueling's pistol's tank): one join, to the middle row, filtered on its key column — the far row is never read.
public sealed class TwoHopReferenceTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();
    private readonly SqlCommandLog _log = new();

    public void Dispose() => _sqlite.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_reference_two_hops_away_compared_with_an_id_is_one_join_filtered_on_the_middle_row_s_key()
    {
        await using var database = await StartDatabaseAsync();
        var (east, west) = (Sluice.Named("East"), Sluice.Named("West"));
        await east.Save(cancellationToken: Token);
        await west.Save(cancellationToken: Token);
        var (one, two) = (Spigot.On(east, "1"), Spigot.On(west, "2"));
        await one.Save(cancellationToken: Token);
        await two.Save(cancellationToken: Token);
        await Decant.Through(one, 10).Save(cancellationToken: Token);
        await Decant.Through(two, 20).Save(cancellationToken: Token);
        _log.Clear();

        var litres = await Decant.Where(d => d.Spigot.Sluice == east.Id).Select(d => d.Litres);

        var sql = Assert.Single(_log.Texts, static t => t.Contains("\"litres\"", StringComparison.Ordinal));
        Assert.Equal([10], litres);
        Assert.Single(Regex.Matches(sql, @"\bJOIN\b", RegexOptions.IgnoreCase));
        Assert.Matches(@"""sluice_id""\s*=\s*@", sql);
    }

    private Task<TestDatabase> StartDatabaseAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString).AddInterceptors(_log));
}
