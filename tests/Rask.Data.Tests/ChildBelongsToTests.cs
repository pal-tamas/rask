using Microsoft.EntityFrameworkCore;

namespace Rask.Data.Tests;

/// <summary>
///     A <c>BelongsTo</c> to a child of another aggregate, through the store's declarations as an app's fueling uses them: a
///     dispense counted at one hose of an island is numbered within that hose (<c>Numbered</c>), refused while the hose is
///     sealed (<c>LockedBy</c>), compared and joined in a query, and keeps its hose while the island's hoses are reordered or
///     removed around it; a hose removed while a dispense names it is refused, as a referenced aggregate's delete is.
/// </summary>
public sealed class ChildBelongsToTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();

    private bool _open = true;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _sqlite.Dispose();

    [Fact]
    public async Task The_id_is_read_off_the_reference_and_a_query_compares_it_with_the_hoses_id()
    {
        await using var database = await Start();
        var (_, a, b) = await IslandOfTwo();
        await Dispense.At(a, 8).Save(cancellationToken: Token);
        await Dispense.At(b, 9).Save(cancellationToken: Token);

        var atB = await database.Context.Set<Dispense>().AsNoTracking().SingleAsync(d => d.CountedAt == b, Token);

        Assert.Equal(b, atB.CountedAt?.Id);
        Assert.Equal(9, atB.Hour);
    }

    [Fact]
    public async Task A_read_face_query_joins_the_hose_by_the_reference()
    {
        await using var database = await Start();
        var (_, a, b) = await IslandOfTwo();
        await Dispense.At(a, 8, 10m).Save(cancellationToken: Token);
        await Dispense.At(b, 9, 20m).Save(cancellationToken: Token);
        await Dispense.At(b, 10, 30m).Save(cancellationToken: Token);

        var atB = await Dispense.Where(d => d.CountedAt!.Name == "B");
        var included = (await Dispense.Include(d => d.CountedAt)).Single(static d => d.Hour == 8);

        Assert.Equal([20m, 30m], atB.Select(static d => d.Litres).Order());
        Assert.Equal("A", included.CountedAt!.Name);
    }

    [Fact]
    public async Task Dispenses_are_numbered_within_the_hose_they_are_counted_at()
    {
        await using var database = await Start();
        var (_, a, b) = await IslandOfTwo();
        var late = Dispense.At(a, 9);
        var early = Dispense.At(a, 8);
        var other = Dispense.At(b, 7);

        await late.Save(cancellationToken: Token);
        await early.Save(cancellationToken: Token);
        await other.Save(cancellationToken: Token);

        Assert.Equal([2, 1, 1], await Sequences(late, early, other));
    }

    [Fact]
    public async Task A_dispense_moved_to_another_hose_is_renumbered_in_both()
    {
        await using var database = await Start();
        var (_, a, b) = await IslandOfTwo();
        var first = Dispense.At(a, 8);
        var moved = Dispense.At(a, 9);
        var there = Dispense.At(b, 10);
        foreach (var dispense in (Dispense[])[first, moved, there])
        {
            await dispense.Save(cancellationToken: Token);
        }

        var found = await Dispense.Find(moved.Id, Token);
        found.MoveTo(b);
        await found.Save(cancellationToken: Token);

        Assert.Equal([1, 1, 2], await Sequences(first, moved, there));
    }

    [Fact]
    public async Task A_sealed_hose_locks_the_dispenses_counted_at_it_under_the_reference()
    {
        await using var database = await Start();
        var (island, a, b) = await IslandOfTwo();
        var dispense = Dispense.At(a, 8);
        await dispense.Save(cancellationToken: Token);
        var sealing = await Island.Find(island, Token);
        sealing.Seal(a);
        await sealing.Save(cancellationToken: Token);

        var found = await Dispense.Find(dispense.Id, Token);
        found.Correct(99m);
        var changed = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => found.Save(cancellationToken: Token));
        var added = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => Dispense.At(a, 9).Save(cancellationToken: Token));
        await Dispense.At(b, 9).Save(cancellationToken: Token);

        Assert.Equal(Dispense.HoseSealed, Assert.Single(changed.Failures).Message);
        Assert.True(added.Errors.ContainsKey(nameof(Dispense.CountedAt)));
        Assert.Equal(10m, (await Dispense.Find(dispense.Id, Token)).Litres);
    }

    [Fact]
    public async Task Removing_a_hose_a_dispense_is_counted_at_is_refused_and_the_island_keeps_it()
    {
        await using var database = await Start();
        var (island, a, _) = await IslandOfTwo();
        await Dispense.At(a, 8).Save(cancellationToken: Token);

        var found = await Island.Find(island, Token);
        found.Remove(a);
        var refused = await Assert.ThrowsAsync<InUse>(() => found.Save(cancellationToken: Token));
        database.Context.ChangeTracker.Clear();

        Assert.Equal(Hose.InUse, Assert.Single(refused.Failures).Message);
        Assert.Equal(["A", "B"], (await Island.Find(island, Token)).Hoses.Select(static h => h.Name));
    }

    [Fact]
    public async Task Deleting_the_island_whose_hose_a_dispense_is_counted_at_is_refused()
    {
        await using var database = await Start();
        var (island, a, _) = await IslandOfTwo();
        await Dispense.At(a, 8).Save(cancellationToken: Token);

        var refused = await Assert.ThrowsAsync<InUse>(() => Island.Delete(island, cancellationToken: Token));
        database.Context.ChangeTracker.Clear();

        Assert.Equal(Hose.InUse, Assert.Single(refused.Failures).Message);
        Assert.Equal(1, await Island.Count(i => i.Id == island, Token));
    }

    [Fact]
    public async Task Removing_a_hose_before_the_one_named_keeps_the_dispense_at_its_hose_in_the_islands_order()
    {
        await using var database = await Start();
        var (island, a, b) = await IslandOfTwo();
        var dispense = Dispense.At(b, 8);
        await dispense.Save(cancellationToken: Token);

        var found = await Island.Find(island, Token);
        found.Remove(a);
        await found.Save(cancellationToken: Token);
        database.Context.ChangeTracker.Clear();

        Assert.Equal(b, (await Dispense.Find(dispense.Id, Token)).CountedAt?.Id);
        Assert.Equal(["B"], (await Island.Find(island, Token)).Hoses.Select(static h => h.Name));
    }

    [Fact]
    public async Task With_its_gate_shut_a_change_keeps_the_hose_a_check_was_made_at()
    {
        await using var database = await Start();
        var (_, a, b) = await IslandOfTwo();
        var check = HoseCheck.Of("first", a);
        await check.Save(cancellationToken: Token);
        _open = false;

        var found = await HoseCheck.Find(check.Id, Token);
        found.Describe("second", b);
        await found.Save(cancellationToken: Token);
        var added = HoseCheck.Of("third", b);
        await added.Save(cancellationToken: Token);

        var stored = await HoseCheck.Find(check.Id, Token);
        Assert.Equal(("second", a), (stored.Note, stored.CheckedAt?.Id));
        Assert.Null((await HoseCheck.Find(added.Id, Token)).CheckedAt);
    }

    [Fact]
    public async Task With_its_gate_shut_a_read_face_hands_back_neither_the_hose_nor_its_id()
    {
        await using var database = await Start();
        var (_, a, _) = await IslandOfTwo();
        await HoseCheck.Of("first", a).Save(cancellationToken: Token);

        var open = (await HoseCheck.Include(c => c.CheckedAt)).Single();
        _open = false;
        var shut = (await HoseCheck.Include(c => c.CheckedAt)).Single();

        Assert.Equal(a, open.CheckedAtId);
        Assert.Equal("A", open.CheckedAt?.Name);
        Assert.Equal("first", shut.Note);
        Assert.Null(shut.CheckedAtId);
        Assert.Null(shut.CheckedAt);
    }

    [Fact]
    public async Task With_its_gate_open_the_hose_a_check_was_made_at_is_written()
    {
        await using var database = await Start();
        var (_, a, b) = await IslandOfTwo();
        var check = HoseCheck.Of("first", a);
        await check.Save(cancellationToken: Token);

        var found = await HoseCheck.Find(check.Id, Token);
        found.Describe("second", b);
        await found.Save(cancellationToken: Token);

        Assert.Equal(b, (await HoseCheck.Find(check.Id, Token)).CheckedAt?.Id);
    }

    [Fact]
    public async Task A_computed_reference_to_a_hose_numbers_within_the_hose_it_counts_at_and_moving_renumbers()
    {
        await using var database = await Start();
        var (_, a, b) = await IslandOfTwo();
        var first = Reckoning.At(a, 8);
        var moved = Reckoning.At(a, 9);
        var there = Reckoning.At(b, 10);
        foreach (var tally in (Reckoning[])[first, moved, there])
        {
            await tally.Save(cancellationToken: Token);
        }

        var before = await ReckoningSequences(first, moved, there);
        var found = await Reckoning.Find(moved.Id, Token);
        found.MoveTo(b);
        await found.Save(cancellationToken: Token);
        var atB = await database.Context.Set<Reckoning>().AsNoTracking().CountAsync(t => t.CountedAt == b, Token);

        Assert.Equal([1, 2, 1], before);
        Assert.Equal([1, 1, 2], await ReckoningSequences(first, moved, there));
        Assert.Equal(2, atB);
        Assert.DoesNotContain(
            database.Context.Model.FindEntityType(typeof(Reckoning))!.GetForeignKeys(),
            static f => f.Properties.Any(static p => string.Equals(p.Name, "CountedAtId", StringComparison.Ordinal)));
    }

    // An island with hoses A and B, saved: its id and theirs.
    private static async Task<(Guid Island, HoseId A, HoseId B)> IslandOfTwo()
    {
        var island = Island.Fitted("North", "A", "B");
        await island.Save(cancellationToken: Token);
        return (island.Id, island.Hoses[0].Id, island.Hoses[1].Id);
    }

    private static async Task<int?[]> Sequences(params Dispense[] dispenses)
    {
        await using var db = Db.CreateOwnContext();
        var stored = await db.Set<Dispense>().ToDictionaryAsync(d => d.Id, d => d.Sequence, Token);
        return [.. dispenses.Select(d => stored[d.Id])];
    }

    private static async Task<int?[]> ReckoningSequences(params Reckoning[] tallies)
    {
        await using var db = Db.CreateOwnContext();
        var stored = await db.Set<Reckoning>().ToDictionaryAsync(t => t.Id, t => t.Sequence, Token);
        return [.. tallies.Select(t => stored[t.Id])];
    }

    private Task<TestDatabase> Start() =>
        TestDatabase.Start(
            o => o.UseSqlite(_sqlite.ConnectionString),
            services: s => s.AddRaskGate<HoseModule>((_, _) => _open),
            cancellationToken: Token);
}
