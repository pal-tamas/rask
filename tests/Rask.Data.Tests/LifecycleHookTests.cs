using Microsoft.EntityFrameworkCore;

namespace Rask.Data.Tests;

/// <summary>
///     The rule hooks, each asked on its own path: <c>Saving()</c> on every save that keeps the row, <c>Creating()</c> only
///     when it inserts it, <c>Updating(changed)</c> only when it changes a stored one — told what changes — and
///     <c>Deleting()</c> when it goes, for an aggregate and for its child alike; every problem of a save told at once.
/// </summary>
public sealed class LifecycleHookTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();

    public LifecycleHookTests()
    {
        HookCrate.Asked.Clear();
        HookCrate.WasCapacity = null;
    }

    public void Dispose() => _sqlite.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_new_crate_is_asked_Saving_then_Creating_and_never_Updating()
    {
        await using var database = await StartDatabaseAsync();

        await HookCrate.Of("A", 50).Save(cancellationToken: Token);

        Assert.Equal(["Crate.Saving", "Crate.Creating"], HookCrate.Asked);
    }

    [Fact]
    public async Task A_change_of_a_stored_crate_is_asked_Saving_then_Updating_told_what_changed_and_what_it_was()
    {
        await using var database = await StartDatabaseAsync();
        var crate = await StoredAsync("A", 50);

        crate.Resize(60);
        await crate.Save(cancellationToken: Token);

        Assert.Equal(["Crate.Saving", "Crate.Updating:Capacity"], HookCrate.Asked);
        Assert.Equal(50, HookCrate.WasCapacity);
    }

    [Fact]
    public async Task A_crate_that_only_gains_a_slot_is_told_its_Slots_changed_and_the_new_slot_is_asked_Creating()
    {
        await using var database = await StartDatabaseAsync();
        var crate = await StoredAsync("A", 50);

        crate.Add(3);
        await crate.Save(cancellationToken: Token);

        Assert.Equal(["Slot.Saving", "Slot.Creating", "Crate.Saving", "Crate.Updating:Slots"], HookCrate.Asked);
    }

    [Fact]
    public async Task A_changed_slot_is_asked_Updating_told_its_own_member_and_its_crate_that_Slots_changed()
    {
        await using var database = await StartDatabaseAsync();
        var (crate, slot) = await WithSlotAsync(3);

        crate.Fill(slot, 5);
        await crate.Save(cancellationToken: Token);

        Assert.Equal(["Slot.Saving", "Slot.Updating:Units", "Crate.Saving", "Crate.Updating:Slots"], HookCrate.Asked);
    }

    [Fact]
    public async Task A_slot_let_go_is_asked_Deleting_and_never_Saving()
    {
        await using var database = await StartDatabaseAsync();
        var (crate, slot) = await WithSlotAsync(0);

        crate.Remove(slot);
        await crate.Save(cancellationToken: Token);

        Assert.Equal(["Slot.Deleting", "Crate.Saving", "Crate.Updating:Slots"], HookCrate.Asked);
        Assert.Equal(0, await database.Context.Set<HookSlot>().CountAsync(Token));
    }

    [Fact]
    public async Task A_deleted_crate_is_asked_Deleting_alone()
    {
        await using var database = await StartDatabaseAsync();
        var crate = await StoredAsync("A", 50);

        crate.Delete();
        await crate.Save(cancellationToken: Token);

        Assert.Equal(["Crate.Deleting"], HookCrate.Asked);
        Assert.Equal(0, await database.Context.Set<HookCrate>().CountAsync(Token));
    }

    [Fact]
    public async Task What_Saving_and_Creating_refuse_is_told_at_once_each_under_its_field_and_nothing_is_written()
    {
        await using var database = await StartDatabaseAsync();

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => HookCrate.Of("", 200).Save(cancellationToken: Token));

        Assert.Equal(
            [(HookCrate.NeedsLabel, "Label"), (HookCrate.TooBig, "Capacity")],
            refused.Failures.Select(static f => (f.Message, string.Join(",", f.Fields))));
        Assert.Equal(0, await database.Context.Set<HookCrate>().CountAsync(Token));
    }

    [Fact]
    public async Task Creating_is_not_asked_of_a_stored_crate_however_big_it_is()
    {
        await using var database = await StartDatabaseAsync();
        var crate = await StoredAsync("A", 100);

        crate.Resize(150);
        await crate.Save(cancellationToken: Token);

        Assert.DoesNotContain("Crate.Creating", HookCrate.Asked);
        Assert.Equal(150, (await database.Load<HookCrate>(crate.Id, Token))!.Capacity);
    }

    [Fact]
    public async Task Updating_refuses_with_every_problem_at_once_and_the_crate_keeps_what_it_held()
    {
        await using var database = await StartDatabaseAsync();
        var crate = await StoredAsync("A", 50);
        crate.Seal();
        await crate.Save(cancellationToken: Token);
        var stored = (await HookCrate.Find(crate.Id, Token))!;

        stored.Resize(40);
        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => stored.Save(cancellationToken: Token));

        Assert.Equal([HookCrate.NeverShrinks, HookCrate.SealedStays], refused.Failures.Select(static f => f.Message));
        Assert.Equal(50, (await database.Load<HookCrate>(crate.Id, Token))!.Capacity);
    }

    [Fact]
    public async Task A_slots_Updating_refuses_under_its_row()
    {
        await using var database = await StartDatabaseAsync();
        var (crate, slot) = await WithSlotAsync(3);

        crate.Fill(slot, 1);
        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => crate.Save(cancellationToken: Token));

        Assert.Equal(HookSlot.OnlyFills, Assert.Single(refused.Errors["Slots[0].Units"]));
    }

    [Fact]
    public async Task A_slots_Deleting_refuses_letting_go_of_it_under_the_collection()
    {
        await using var database = await StartDatabaseAsync();
        var (crate, slot) = await WithSlotAsync(2);

        crate.Remove(slot);
        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => crate.Save(cancellationToken: Token));

        Assert.Equal(HookSlot.EmptyFirst, Assert.Single(refused.Errors["Slots"]));
        Assert.Equal(1, await database.Context.Set<HookSlot>().CountAsync(Token));
    }

    [Fact]
    public async Task A_crates_Deleting_refuses_its_delete_as_in_use_and_it_stays()
    {
        await using var database = await StartDatabaseAsync();
        var crate = await StoredAsync("A", 50);
        crate.Seal();
        await crate.Save(cancellationToken: Token);
        var stored = (await HookCrate.Find(crate.Id, Token))!;

        stored.Delete();
        var refused = await Assert.ThrowsAsync<InUse>(() => stored.Save(cancellationToken: Token));

        Assert.Equal(HookCrate.SealedKept, Assert.Single(refused.Failures).Message);
        Assert.Equal(1, await database.Context.Set<HookCrate>().CountAsync(Token));
    }

    private static async Task<HookCrate> StoredAsync(string label, int capacity)
    {
        var crate = HookCrate.Of(label, capacity);
        await crate.Save(cancellationToken: Token);
        HookCrate.Asked.Clear();
        return (await HookCrate.Find(crate.Id, Token))!;
    }

    private static async Task<(HookCrate Crate, Guid Slot)> WithSlotAsync(int units)
    {
        var crate = HookCrate.Of("A", 50);
        var slot = crate.Add(units);
        await crate.Save(cancellationToken: Token);
        HookCrate.Asked.Clear();
        return ((await HookCrate.Find(crate.Id, Token))!, slot.Id);
    }

    private Task<TestDatabase> StartDatabaseAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString), cancellationToken: Token);
}
