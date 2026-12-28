using Microsoft.EntityFrameworkCore;

namespace Rask.Data.Tests;

/// <summary>
///     One row by its id, off the read face: <c>X.Single(id)</c> throws <see cref="NotFound" /> as <c>X.Find(id)</c> does,
///     and <c>X.SingleOrDefault(id)</c> answers null — through the tenant in flight.
/// </summary>
public sealed class ReadByIdTests : IDisposable
{
    private static readonly Guid Acme = new("5c1d6a2e-7f3b-4c8d-9e0a-0000000000a1");
    private static readonly Guid Globex = new("5c1d6a2e-7f3b-4c8d-9e0a-0000000000b2");

    private readonly InMemorySqlite _sqlite = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _sqlite.Dispose();

    [Fact]
    public async Task Single_and_SingleOrDefault_read_the_row_the_id_names()
    {
        await using var database = await Start();
        var id = await Depot(Acme, "North");
        await Depot(Acme, "South");

        using (TenantInFlight.Use(Acme))
        {
            var single = await RefDepot.Single(id, Token);
            var maybe = await RefDepot.SingleOrDefault(id, Token);

            Assert.Equal(("North", "North"), (single.Name, maybe?.Name));
        }
    }

    [Fact]
    public async Task SingleOrDefault_is_null_for_no_row_and_for_another_tenants()
    {
        await using var database = await Start();
        var theirs = await Depot(Globex, "Theirs");

        using (TenantInFlight.Use(Acme))
        {
            var other = await RefDepot.SingleOrDefault(theirs, Token);
            var none = await RefDepot.SingleOrDefault(Guid.NewGuid(), Token);

            Assert.Equal((null, null), (other, none));
        }
    }

    [Fact]
    public async Task Single_of_another_tenants_row_throws_NotFound_naming_the_id()
    {
        await using var database = await Start();
        var theirs = await Depot(Globex, "Theirs");

        using (TenantInFlight.Use(Acme))
        {
            var refused = await Assert.ThrowsAnyAsync<NotFound>(() => RefDepot.Single(theirs, Token));

            Assert.Equal(("No such ref depot.", $"No such ref depot: {theirs}."), (refused.Sentence, refused.Message));
        }
    }

    private static async Task<Guid> Depot(Guid tenant, string name)
    {
        using (TenantInFlight.Use(tenant))
        {
            var depot = RefDepot.Named(name);
            await depot.Save(cancellationToken: Token);
            return depot.Id;
        }
    }

    private Task<TestDatabase> Start() => TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));
}
