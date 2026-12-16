using Microsoft.EntityFrameworkCore;

namespace Rask.Data.Tests;

/// <summary>A tenant's port.</summary>
public sealed class AcrossPort : Aggregate<Guid>
{
    public BelongsTo<GuidShop>? Tenant { get; }

    private AcrossPort() { }

    public string Name { get; private set; } = "";

    public static AcrossPort Named(string name) => new() { Name = name };
}

/// <summary>
/// <c>X.Across(reason)</c> lifts the tenant filter for one read — and only for that read — and asks a reason.
/// </summary>
public sealed class TenantAcrossQueryTests : IDisposable
{
    private static readonly Guid Acme = new("5d0f7a7e-1b0c-4a3e-9b1a-0000000000a1");
    private static readonly Guid Globex = new("5d0f7a7e-1b0c-4a3e-9b1a-0000000000b2");

    private readonly InMemorySqlite _sqlite = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _sqlite.Dispose();

    [Fact]
    public async Task Across_with_a_reason_reads_every_tenants_rows_for_that_query_alone()
    {
        await using var database = await StartDatabaseAsync();
        await SeedAsync();

        int across, own;
        string[] names;
        using (TenantInFlight.Use(Acme))
        {
            names = [.. (await AcrossPort.Across("every port").Select(p => p.Name)).Order(StringComparer.Ordinal)];
            across = await AcrossPort.Across("every port").Count(cancellationToken: Token);
            own = await AcrossPort.Count(cancellationToken: Token);
        }

        Assert.Equal(["acme", "globex"], names);
        Assert.Equal((2, 1), (across, own));
    }

    [Fact]
    public async Task Across_refuses_an_empty_reason()
    {
        await using var database = await StartDatabaseAsync();

        var refused = Record.Exception(() => AcrossPort.Across(" "));

        Assert.IsType<ArgumentException>(refused);
    }

    private static async Task SeedAsync()
    {
        foreach (var (tenant, name) in new[] { (Acme, "acme"), (Globex, "globex") })
        {
            using (TenantInFlight.Use(tenant))
            {
                await AcrossPort.Named(name).Save(cancellationToken: Token);
            }
        }
    }

    private Task<TestDatabase> StartDatabaseAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString), cancellationToken: Token);
}
