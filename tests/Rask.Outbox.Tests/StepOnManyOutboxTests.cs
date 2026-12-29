using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Rask.Tests.Shared;

namespace Rask.Outbox.Tests;

/// <summary>A freight a list of which is sent off at once; sent once only.</summary>
public sealed partial class Freight : Aggregate<Guid>
{
    private Freight() { }

    public string? Carrier { get; private set; }

    internal static Freight Loaded() => new();

    public void Send(string carrier)
    {
        Conflict.When(Carrier is not null, "It is on its way.");
        Carrier = carrier;
        Raise(new Shipped(Id));
    }
}

public sealed class FreightDbContext(DbContextOptions<FreightDbContext> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Freight>();
        modelBuilder.ApplyRaskConventions();
        modelBuilder.AddRaskOutbox();
    }
}

/// <summary>
///     A step run on many stores each row's durable handlers in the one transaction: all of them once every row is taken, none
///     of them when one is refused — so no mail a handler sends goes out for a row that was not saved.
/// </summary>
public sealed class StepOnManyOutboxTests : IAsyncDisposable
{
    private readonly InMemorySqlite _db = new();
    private readonly ShippingLog _log = new();
    private readonly ServiceProvider _provider;
    private readonly IDisposable _facade;

    public StepOnManyOutboxTests()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(_log);
        services.AddRaskEvents();
        services.AddRaskOutbox<FreightDbContext>();
        services.AddRaskData<FreightDbContext>();
        services.AddDbContextFactory<FreightDbContext>((sp, o) => o
            .UseSqlite(_db.ConnectionString)
            .AddInterceptors(sp.GetServices<ISaveChangesInterceptor>()));
        _provider = services.BuildServiceProvider();

        var contexts = _provider.GetRequiredService<IDbContextFactory<FreightDbContext>>();
        using var db = contexts.CreateDbContext();
        db.Database.EnsureCreated();
        _facade = Db.Use(contexts);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask DisposeAsync()
    {
        _facade.Dispose();
        await _provider.DisposeAsync();
        await _db.DisposeAsync();
    }

    [Fact]
    public async Task One_refused_row_leaves_nothing_of_the_others_for_the_outbox_to_deliver()
    {
        Guid[] ids = [await Loaded(), await Loaded(), await Loaded()];
        await Freight.Send(ids[1], "Ann", Token);
        await Deliver();
        var before = _log.Ran;

        var refused = await Assert.ThrowsAsync<RowsRefused<Guid>>(() => Freight.Send(ids, "Bob", Token));
        await Deliver();

        Assert.Equal(1, Assert.Single(refused.Rows).Index);
        Assert.Equal(before, _log.Ran);
        Assert.Equal(["Ann"], await Carriers());
    }

    [Fact]
    public async Task Every_rows_handlers_are_delivered_once_all_are_taken()
    {
        Guid[] ids = [await Loaded(), await Loaded()];

        await Freight.Send(ids, "Bob", Token);
        await Deliver();

        // The dashboard's handler runs in memory after the commit, the receipt's and the charge's from the outbox.
        Assert.Equal(6, _log.Ran.Count);
        Assert.Equal(["Bob", "Bob"], await Carriers());
    }

    private async Task<Guid> Loaded()
    {
        await using var db = Open();
        var freight = Freight.Loaded();
        db.Add(freight);
        await db.SaveChangesAsync(Token);
        return freight.Id;
    }

    private async Task<List<string?>> Carriers()
    {
        await using var db = Open();
        return await db.Set<Freight>().Where(static f => f.Carrier != null).Select(static f => f.Carrier).ToListAsync(Token);
    }

    private Task Deliver() =>
        _provider.GetServices<IHostedService>().OfType<OutboxProcessor<FreightDbContext>>().Single().RunCycleAsync(Token);

    private FreightDbContext Open() => _provider.GetRequiredService<IDbContextFactory<FreightDbContext>>().CreateDbContext();
}
