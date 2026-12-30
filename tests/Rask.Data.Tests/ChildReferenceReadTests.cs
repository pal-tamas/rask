using Microsoft.EntityFrameworkCore;

namespace Rask.Data.Tests;

/// <summary>A stand and its rails: each rail draws from one yard.</summary>
public sealed class Dispenser : Aggregate<Guid>
{
    private readonly List<Rail> _rails = [];

    private Dispenser() { }

    public IReadOnlyCollection<Rail> Rails => _rails;

    public static Dispenser Installed() => new();

    public Rail Fit(int yardId)
    {
        var rail = Rail.On(yardId);
        _rails.Add(rail);
        return rail;
    }

    public new void Delete() => base.Delete();
}

public sealed class Rail : Entity<Guid>
{
    private Rail() { }

    public int YardId { get; private set; }

    internal static Rail On(int yardId) => new() { YardId = yardId };
}

/// <summary>Another aggregate that names a rail — a child of the dispenser — by its id, and nothing more.</summary>
public sealed class Refill : Aggregate<Guid>
{
    private Refill() { }

    public Guid RailId { get; private set; }

    public decimal Litres { get; private set; }

    public static Refill Through(Guid rail, decimal litres) =>
        new() { RailId = rail, Litres = litres };

    public new void Delete() => base.Delete();
}

/// <summary>
/// The read side joins by id to another aggregate's child: a refill's <c>RailId</c> reaches the rail under its
/// dispenser, so a yard's refills are one query — while the refill itself still holds nothing but the id.
/// </summary>
public sealed class ChildReferenceReadTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    [Fact]
    public async Task A_read_filters_by_a_column_of_another_aggregates_child_in_one_query()
    {
        await using var database = await StartDatabaseAsync();
        var dispenser = Dispenser.Installed();
        var seven = dispenser.Fit(yardId: 7);
        var eight = dispenser.Fit(yardId: 8);
        await dispenser.Save(cancellationToken: TestContext.Current.CancellationToken);
        await Refill.Through(seven.Id, 10m).Save(cancellationToken: TestContext.Current.CancellationToken);
        await Refill.Through(seven.Id, 20m).Save(cancellationToken: TestContext.Current.CancellationToken);
        await Refill.Through(eight.Id, 40m).Save(cancellationToken: TestContext.Current.CancellationToken);

        var fromSeven = await Refill.Where(r => r.Rail.YardId == 7);

        Assert.Equal([10m, 20m], fromSeven.Select(r => r.Litres).Order());
    }

    private Task<TestDatabase> StartDatabaseAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));
}
