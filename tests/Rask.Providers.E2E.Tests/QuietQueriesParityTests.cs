using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Rask.Providers.E2E.Tests;

/// <summary>
///     What Rask asks of a server for a list, a picker, a row by its id and a save gives EF Core nothing to warn of: a warning an app
///     cannot settle hides the ones it can.
/// </summary>
public abstract class QuietQueriesParityTests(ProviderLeg leg) : ParityTests<DraftMergeDbContext>(leg)
{
    private readonly List<string> _said = [];

    private protected override DraftMergeDbContext Open() => Leg.Open<DraftMergeDbContext>(o => new DraftMergeDbContext(Heard(o)));

    [Fact]
    public async Task A_list_a_picker_a_row_and_a_save_are_asked_with_no_warning_of_EF_Core()
    {
        RequireServer();
        using var write = Db.Use(Open);
        using var read = ReadDb.Use(() => Leg.Open<RaskReadDbContext>(o => new RaskReadDbContext(Heard(o))));
        var made = await Xebec.Create(new() { Name = "Corsair", Panniers = [new() { Goods = "Salt", Weight = 10 }] }, Ct);
        await Xebec.Create(new() { Name = "Privateer" }, Ct);
        await Xebec.Update(made.Id, new Xebec.UpdateRequest { Name = "Galley" }, Ct);

        var page = await Xebec.Where(x => x.Name != "").Paginate(1, 1, Ct);
        var offered = await Xebec.Choices(x => x.Name).Page("", 0, 10, [made.Id], Ct);
        var named = await Xebec.Choice(made.Id, x => x.Name, cancellationToken: Ct);
        var one = await Xebec.Single(made.Id, Ct);
        var first = await Xebec.Where(x => x.Name == "Galley").First(Ct);
        var none = await Xebec.Where(x => x.Name == "Xebec").SingleOrDefault(Ct);

        Assert.Equal((2, 2, "Galley"), (page.Total, offered.Total, named?.Text));
        Assert.Equal(("Galley", made.Id), (one.Name, first.Id));
        Assert.Null(none);
        lock (_said)
        {
            Assert.Empty(_said);
        }
    }

    private DbContextOptions<T> Heard<T>(DbContextOptions<T> options)
        where T : DbContext =>
        new DbContextOptionsBuilder<T>(options).LogTo(
            said =>
            {
                lock (_said)
                {
                    _said.Add(said);
                }
            },
            LogLevel.Warning).Options;
}

// Db.Use binds the test alone, but the servers' collections run their classes one at a time.
[Collection(SqlServerCollection.Name)]
public sealed class SqliteQuietQueriesParityTests() : QuietQueriesParityTests(ProviderLeg.Sqlite("quiet"));

[Collection(SqlServerCollection.Name)]
public sealed class SqlServerQuietQueriesParityTests() : QuietQueriesParityTests(ProviderLeg.SqlServer("rask_e2e_quiet"));

[Collection(PostgresCollection.Name)]
public sealed class PostgresQuietQueriesParityTests() : QuietQueriesParityTests(ProviderLeg.Postgres(DraftMergeDbContext.Schema));
