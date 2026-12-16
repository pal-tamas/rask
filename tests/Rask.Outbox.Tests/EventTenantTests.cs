using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Rask.Tests.Shared;

namespace Rask.Outbox.Tests;

/// <summary>The tenant a parcel belongs to.</summary>
public sealed class CrateDepot : Aggregate<Guid>
{
    private CrateDepot() { }

    public string Name { get; private set; } = "";

    public static CrateDepot Named(string name) => new() { Name = name };
}

/// <summary>A tenant's parcel, which says when it is sent.</summary>
public sealed class Crate : Aggregate<Guid>
{
    public BelongsTo<CrateDepot>? Tenant { get; }

    private Crate() { }

    public string Label { get; private set; } = "";

    public static Crate Packed(string label) => new() { Label = label };

    public void Send() => Raise(new CrateShipped(Id));
}

public sealed record CrateShipped(Guid Crate) : IEvent;

/// <summary>What hears a parcel sent, and the tenant each heard it in.</summary>
public static class CrateShippedHandlers
{
    internal static ConcurrentQueue<(Guid Crate, string How, Guid? Tenant)> Heard { get; } = new();

    static Task On(CrateShipped e)
    {
        Heard.Enqueue((e.Crate, "durable", TenantInFlight.Key));
        return Task.CompletedTask;
    }

    [Immediate]
    static Task On(CrateShipped e, CancellationToken cancellationToken)
    {
        Heard.Enqueue((e.Crate, "immediate", TenantInFlight.Key));
        return Task.CompletedTask;
    }
}

/// <summary>
///     A handler runs in the tenant its event was raised in — the tenant of the row that raised it — with nothing said in
///     the handler: in memory after the commit, and from the outbox later.
/// </summary>
public sealed class EventTenantTests : IDisposable
{
    private readonly InMemorySqlite _db = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task An_event_raised_in_a_tenant_is_handled_in_that_tenant_in_memory_and_from_the_outbox()
    {
        await using var database = await Start();
        using var outbox = Outbox.Fake();
        var (shop, parcel) = await Pack(database);

        using (TenantInFlight.Use(shop))
        {
            parcel.Send();
            await database.Context.SaveChangesAsync(Ct);
        }
        await outbox.Run(Ct);

        Assert.Equal(InShop(shop), HeardFor(parcel));
    }

    [Fact]
    public async Task An_event_raised_under_Across_is_handled_in_the_tenant_of_the_row_that_raised_it()
    {
        await using var database = await Start();
        using var outbox = Outbox.Fake();
        var (shop, parcel) = await Pack(database);

        using (TenantInFlight.Across())
        {
            parcel.Send();
            await database.Context.SaveChangesAsync(Ct);
        }
        await outbox.Run(Ct);

        Assert.Equal(InShop(shop), HeardFor(parcel));
    }

    [Fact]
    public async Task A_stored_event_raised_under_Across_records_the_tenant_of_the_row_that_raised_it()
    {
        await using var database = await Start();
        var (shop, parcel) = await Pack(database);

        using (TenantInFlight.Across())
        {
            parcel.Send();
            await database.Context.SaveChangesAsync(Ct);
        }

        var tenants = await database.Context.Set<OutboxMessage>().Select(m => m.TenantId).ToListAsync(Ct);
        Assert.Equal<Guid?>([shop], tenants);
    }

    private static async Task<(Guid Shop, Crate Crate)> Pack(TestDatabase database)
    {
        var shop = CrateDepot.Named("acme");
        database.Context.Add(shop);
        await database.Context.SaveChangesAsync(Ct);

        var parcel = Crate.Packed("glass");
        using (TenantInFlight.Use(shop.Id))
        {
            database.Context.Add(parcel);
            await database.Context.SaveChangesAsync(Ct);
        }

        return (shop.Id, parcel);
    }

    private static (string How, Guid? Tenant)[] InShop(Guid shop) => [("durable", shop), ("immediate", shop)];

    private static (string How, Guid? Tenant)[] HeardFor(Crate parcel) =>
        [.. CrateShippedHandlers.Heard.Where(h => h.Crate == parcel.Id).Select(h => (h.How, h.Tenant)).OrderBy(h => h.How, StringComparer.Ordinal)];

    private Task<TestDatabase<ShopWithOutboxContext>> Start() =>
        TestDatabase.Start<ShopWithOutboxContext>(
            o => o.UseSqlite(_db.ConnectionString),
            services: s => s.AddSingleton(new ShippingLog()).AddSingleton(new Recorder()),
            cancellationToken: Ct);
}
