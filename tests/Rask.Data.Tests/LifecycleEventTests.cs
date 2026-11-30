using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace Rask.Data.Tests;

public sealed partial record LcLabel(string Value) : Text(Value, MaxLength: 40);

/// <summary>A crate of items: its lifecycle events are generated beside it — LcCrateCreated, LcCrateUpdated, LcCrateDeleted.</summary>
public sealed class LcCrate : Aggregate<Guid>, IVersioned, IDeletable
{
    private readonly List<LcItem> _items = [];

    private LcCrate() { } // EF materialization

    public string Owner { get; private set; } = "";

    public LcLabel Label { get; private set; }

    public int Weight { get; private set; }

    public IReadOnlyCollection<LcItem> Items => _items;

    internal static LcCrate Packed(string owner, string label, int weight) =>
        new() { Id = Guid.CreateVersion7(), Owner = owner, Label = LcLabel.Create(label), Weight = weight };

    public void Relabel(string label) => Label = LcLabel.Create(label);

    public void Weigh(int weight) => Weight = weight;

    public void Put(string name) => _items.Add(LcItem.Named(name));
}

public sealed class LcItem : Entity<Guid>
{
    private LcItem() { } // EF materialization

    public string Name { get; private set; } = "";

    internal static LcItem Named(string name) => new() { Id = Guid.CreateVersion7(), Name = name };
}

/// <summary>A pallet keyed by the store: its LcCrateCreated-like event must wait for the key the insert gives it.</summary>
public sealed class LcPallet : Aggregate<int>
{
    private LcPallet() { } // EF materialization

    public string Bay { get; private set; } = "";

    internal static LcPallet Stacked(string bay) => new() { Bay = bay };
}

/// <summary>What hears the crates: a durable handler of their delete, and one run at once of their create.</summary>
public static class LcCrateLog
{
    internal static System.Collections.Concurrent.ConcurrentQueue<string> Heard { get; } = new();

    static Task On(LcCrateDeleted e, IServiceProvider services)
    {
        Heard.Enqueue($"deleted:{e.Was.Owner}");
        return Task.CompletedTask;
    }

    [Immediate]
    static Task On(LcCrateCreated e, CancellationToken cancellationToken)
    {
        Heard.Enqueue($"created:{e.Id}");
        return Task.CompletedTask;
    }
}

/// <summary>
///     Every save raises the aggregate's generated lifecycle event — XCreated, XUpdated with what changed and what it was,
///     XDeleted with the row as it was — when something hears it (here, the test's fake).
/// </summary>
public sealed class LifecycleEventTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_insert_raises_the_aggregates_Created_event_with_its_id()
    {
        await using var database = await Start();
        using var events = Events.Fake();

        var crate = await Pack(database);

        Assert.Equal(crate.Id, events.Raised<LcCrateCreated>().Only().Id);
        events.Raised<LcCrateUpdated>().None();
    }

    [Fact]
    public async Task A_key_the_store_makes_reaches_the_Created_event()
    {
        await using var database = await Start();
        using var events = Events.Fake();

        var pallet = LcPallet.Stacked("B-4");
        database.Context.Add(pallet);
        await database.Context.SaveChangesAsync(Token);

        Assert.NotEqual(0, pallet.Id);
        Assert.Equal(pallet.Id, events.Raised<LcPalletCreated>().Only().Id);
    }

    [Fact]
    public async Task A_change_raises_Updated_saying_what_changed_and_what_it_was()
    {
        await using var database = await Start();
        var crate = await Pack(database);
        using var events = Events.Fake();

        crate.Weigh(12);
        crate.Relabel("fragile");
        await database.Context.SaveChangesAsync(Token);

        var changed = events.Raised<LcCrateUpdated>().Only().Changed;
        Assert.True(changed.Has(c => c.Weight));
        Assert.True(changed.Has(c => c.Label));
        Assert.False(changed.Has(c => c.Owner));
        Assert.Equal(7, changed.Was(c => c.Weight));
        Assert.Equal("glass", changed.Was(c => c.Label).Value);
        Assert.Equal("glass", changed.Was(c => c.Label.Value));
    }

    [Fact]
    public async Task A_BelongsTo_changed_is_named_as_the_rules_name_it_and_carries_no_old_value()
    {
        await using var database = await Start();
        var filed = LedgerReturn.Named("Q3");
        var fill = HeldFill.Of(40);
        database.Context.AddRange(filed, fill);
        await database.Context.SaveChangesAsync(Token);
        using var events = Events.Fake();

        fill.HoldFor(filed);
        await database.Context.SaveChangesAsync(Token);

        var changed = events.Raised<HeldFillUpdated>().Only().Changed;
        Assert.Equal(["HeldBy"], changed.Members);
        Assert.True(changed.Has(f => f.HeldBy));
        Assert.False(changed.Has(f => f.Litres));
        Assert.Throws<InvalidOperationException>(() => changed.Was(f => f.HeldBy));
    }

    [Fact]
    public async Task A_save_that_changes_nothing_raises_no_Updated()
    {
        await using var database = await Start();
        var crate = await Pack(database);
        using var events = Events.Fake();

        crate.Weigh(7);
        await database.Context.SaveChangesAsync(Token);

        events.Raised<LcCrateUpdated>().None();
    }

    [Fact]
    public async Task A_child_added_is_a_change_of_its_collection()
    {
        await using var database = await Start();
        var crate = await Pack(database);
        using var events = Events.Fake();

        crate.Put("cup");
        await database.Context.SaveChangesAsync(Token);

        var changed = events.Raised<LcCrateUpdated>().Only().Changed;
        Assert.True(changed.Has(c => c.Items));
        Assert.False(changed.Has(c => c.Weight));
        Assert.Throws<InvalidOperationException>(() => changed.Was(c => c.Items));
    }

    [Fact]
    public async Task A_delete_raises_Deleted_carrying_the_row_as_it_was()
    {
        await using var database = await Start();
        var crate = await Pack(database, "plate");
        using var events = Events.Fake();

        database.Context.Remove(crate);
        await database.Context.SaveChangesAsync(Token);

        var deleted = events.Raised<LcCrateDeleted>().Only();
        Assert.Equal(crate.Id, deleted.Id);
        Assert.Equal("ada", deleted.Was.Owner);
        Assert.Equal(7, deleted.Was.Weight);
        Assert.Equal(["plate"], deleted.Was.Items.Select(i => i.Name));
        events.Raised<LcCrateUpdated>().None();
    }

    [Fact]
    public async Task A_delete_rolled_back_raises_nothing()
    {
        await using var database = await Start();
        var crate = await Pack(database);
        using var events = Events.Fake();

        await Assert.ThrowsAsync<InvalidOperationException>(() => Db.Transaction(async () =>
        {
            await LcCrate.Delete(crate.Id, crate.Version, cancellationToken: Token);
            throw new InvalidOperationException("changed my mind");
        }, cancellationToken: Token));

        events.Raised<LcCrateDeleted>().None();
    }

    [Fact]
    public async Task What_changed_reads_back_from_the_outbox_json()
    {
        await using var database = await Start();
        var crate = await Pack(database);
        using var events = Events.Fake();
        crate.Weigh(9);
        crate.Relabel("fragile");
        await database.Context.SaveChangesAsync(Token);
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);

        var stored = JsonSerializer.Serialize(events.Raised<LcCrateUpdated>().Only(), options);
        var read = JsonSerializer.Deserialize<LcCrateUpdated>(stored, options)!;

        Assert.True(read.Changed.Has(c => c.Weight));
        Assert.Equal(7, read.Changed.Was(c => c.Weight));
        Assert.Equal("glass", read.Changed.Was(c => c.Label).Value);
    }

    [Fact]
    public async Task Deliver_runs_the_handlers_of_what_the_saves_raised_durable_ones_included()
    {
        await using var database = await Start();
        using var events = Events.Fake();
        var crate = await Pack(database);
        database.Context.Remove(crate);
        await database.Context.SaveChangesAsync(Token);

        await Events.Deliver(Token);

        Assert.Contains($"created:{crate.Id}", LcCrateLog.Heard);
        Assert.Contains("deleted:ada", LcCrateLog.Heard);
    }

    private async Task<TestDatabase> Start() =>
        await TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString), cancellationToken: Token);

    private static async Task<LcCrate> Pack(TestDatabase database, params string[] items)
    {
        var crate = LcCrate.Packed("ada", "glass", 7);
        foreach (var item in items)
        {
            crate.Put(item);
        }

        database.Context.Add(crate);
        await database.Context.SaveChangesAsync(Token);
        return crate;
    }
}
