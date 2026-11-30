using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Rask.Background;
using Rask.Cqrs;
using Rask.Data;
using Rask.Tests.Shared;

namespace Rask.WebPush.Tests;

/// <summary>The subscriber table and the job queue, under Rask's conventions, as an app's context maps them.</summary>
public sealed class PrunedPushDbContext(DbContextOptions<PrunedPushDbContext> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.AddRaskWebPush();
        modelBuilder.AddRaskJobs();
        modelBuilder.ApplyRaskConventions();
    }
}

/// <summary>
/// <c>Prune:PushSubscriber</c>: a subscription the push service refused, or one past the expiry its browser gave, can never
/// be sent to again, so it is deleted daily — and a live one is kept.
/// </summary>
public sealed class PushPruneTests : IAsyncDisposable
{
    private readonly InMemorySqlite _database = new();
    private readonly StubSender _sender = new();
    private readonly ServiceProvider _app;

    public PushPruneTests()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddRaskCqrs();
        services.AddRaskData<PrunedPushDbContext>();
        services.AddRaskJobs<PrunedPushDbContext>();
        services.AddRaskWebPush<PrunedPushDbContext>();
        services.AddDbContextFactory<PrunedPushDbContext>(o => o.UseSqlite(_database.ConnectionString));
        services.AddSingleton<IWebPush>(_sender);
        _app = services.BuildServiceProvider();

        using var db = _app.GetRequiredService<IDbContextFactory<PrunedPushDbContext>>().CreateDbContext();
        db.Database.EnsureCreated();
    }

    [Fact]
    public async Task The_prune_deletes_the_refused_and_the_expired_subscriptions_daily_and_keeps_the_live_one()
    {
        var push = _app.GetRequiredService<IPush>();
        await push.Subscribe(PushHarness.Browser("phone"), TestContext.Current.CancellationToken);
        await push.Subscribe(PushHarness.Browser("uninstalled"), TestContext.Current.CancellationToken);
        await push.Subscribe(PushHarness.Browser("lapsed") with { ExpirationTime = 1_000 }, TestContext.Current.CancellationToken);
        _sender.Gone.Add("https://push.example/uninstalled");
        await push.Send(WebPushMessage.Text("Hello"), TestContext.Current.CancellationToken);

        await BatteryPrune.Run(_app, "PushSubscriber", TestContext.Current.CancellationToken);

        Assert.Equal(["https://push.example/phone"], Endpoints());
        Assert.Equal(
            ("daily at 03:00", TimeSpan.Zero),
            (BatteryPrune.Of(_app, "PushSubscriber").Schedule!.ToString(), BatteryPrune.Of(_app, "PushSubscriber").Keep));
    }

    public async ValueTask DisposeAsync()
    {
        await _app.DisposeAsync();
        _database.Dispose();
    }

    private List<string> Endpoints()
    {
        using var db = _app.GetRequiredService<IDbContextFactory<PrunedPushDbContext>>().CreateDbContext();
        return [.. db.Set<PushSubscriber>().Select(s => s.Endpoint).Order()];
    }
}
