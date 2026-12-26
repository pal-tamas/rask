using Microsoft.EntityFrameworkCore;

namespace Rask.Data.Tests;

// A versioned entry refused because the version moved on tries the same step on the fresh aggregate, saving nothing:
// the step's own refusal (or a gone row) is the answer when it refuses there, the concurrency sentence when it would
// pass. An entry that takes no version is untouched by it.
public sealed class StaleRefusalTests : IDisposable
{
    private const string ChangedMeanwhile = "Someone else changed this in the meantime. Reload it and try again.";

    private readonly InMemorySqlite _sqlite = new();
    private readonly ManualClock _clock = new(new DateTimeOffset(2026, 11, 30, 9, 0, 0, TimeSpan.Zero));

    public void Dispose() => _sqlite.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Closing_twice_from_two_stale_screens_tells_the_second_it_is_already_closed()
    {
        await using var database = await StartDatabaseAsync();
        var period = await OpenedAsync();
        await Fiscal.Close(period.Id, new RowVersion(1), Token);

        var refused = await Assert.ThrowsAsync<Stale>(() => Fiscal.Close(period.Id, new RowVersion(1), Token));

        var failure = Assert.Single(refused.Failures);
        Assert.Equal("This period is already closed.", failure.Message);
        Assert.Empty(failure.Fields);
        Assert.Equal(2, (await database.Load<Fiscal>(period.Id, Token))!.Version.Value);
    }

    [Fact]
    public async Task A_field_edited_meanwhile_keeps_the_concurrency_refusal_and_writes_nothing()
    {
        await using var database = await StartDatabaseAsync();
        var period = await OpenedAsync();
        await Fiscal.Rename(period.Id, new RowVersion(1), "November", Token);

        var refused = await Assert.ThrowsAsync<Stale>(() => Fiscal.Close(period.Id, new RowVersion(1), Token));

        Assert.Equal(ChangedMeanwhile, Assert.Single(refused.Failures).Message);
        var stored = await database.Load<Fiscal>(period.Id, Token);
        Assert.Equal((false, 2), (stored!.Closed, stored.Version.Value));
    }

    [Fact]
    public async Task A_save_rule_the_fresh_state_breaks_is_told_under_its_field()
    {
        await using var database = await StartDatabaseAsync();
        var period = await OpenedAsync();
        await Fiscal.Close(period.Id, new RowVersion(1), Token);

        var refused = await Assert.ThrowsAsync<Stale>(() => Fiscal.Plan(period.Id, new RowVersion(1), 500, Token));

        var failure = Assert.Single(refused.Failures);
        Assert.Equal("A closed period takes at most 100.", failure.Message);
        Assert.Equal(["Budget"], failure.Fields);
        Assert.Equal(0, (await database.Load<Fiscal>(period.Id, Token))!.Budget);
    }

    [Fact]
    public async Task The_aggregate_taking_overload_answers_a_stale_copy_the_same_way()
    {
        await using var database = await StartDatabaseAsync();
        var period = await OpenedAsync();
        var screen = (await Fiscal.Find(period.Id, Token))!;
        await Fiscal.Close(period.Id, new RowVersion(1), Token);

        var refused = await Assert.ThrowsAsync<Stale>(() => Fiscal.Close(screen, Token));

        Assert.Equal("This period is already closed.", Assert.Single(refused.Failures).Message);
    }

    [Fact]
    public async Task Deleting_a_row_deleted_meanwhile_says_it_is_gone()
    {
        await using var database = await StartDatabaseAsync();
        var period = await OpenedAsync();
        await Fiscal.Delete(period.Id, new RowVersion(1), Token);

        var refused = await Assert.ThrowsAnyAsync<NotFound>(() => Fiscal.Delete(period.Id, new RowVersion(1), Token));

        Assert.Equal("Someone else deleted this in the meantime.", Assert.Single(refused.Failures).Message);
    }

    [Fact]
    public async Task A_step_on_a_row_deleted_meanwhile_says_it_is_gone()
    {
        await using var database = await StartDatabaseAsync();
        var period = await OpenedAsync();
        await Fiscal.Delete(period.Id, new RowVersion(1), Token);

        var refused = await Assert.ThrowsAnyAsync<NotFound>(() => Fiscal.Close(period.Id, new RowVersion(1), Token));

        Assert.Equal("Someone else deleted this in the meantime.", Assert.Single(refused.Failures).Message);
    }

    [Fact]
    public async Task A_stale_delete_its_rules_refuse_on_the_fresh_row_is_told_why()
    {
        await using var database = await StartDatabaseAsync();
        var period = await OpenedAsync();
        await Fiscal.Close(period.Id, new RowVersion(1), Token);

        var refused = await Assert.ThrowsAsync<Stale>(() => Fiscal.Delete(period.Id, new RowVersion(1), Token));

        Assert.Equal("A closed period is kept.", Assert.Single(refused.Failures).Message);
        Assert.NotNull(await database.Load<Fiscal>(period.Id, Token));
    }

    [Fact]
    public async Task A_stale_delete_that_would_pass_on_the_fresh_row_keeps_the_concurrency_refusal()
    {
        await using var database = await StartDatabaseAsync();
        var period = await OpenedAsync();
        await Fiscal.Rename(period.Id, new RowVersion(1), "November", Token);

        var refused = await Assert.ThrowsAsync<Stale>(() => Fiscal.Delete(period.Id, new RowVersion(1), Token));

        Assert.Equal(ChangedMeanwhile, Assert.Single(refused.Failures).Message);
        Assert.NotNull(await database.Load<Fiscal>(period.Id, Token));
    }

    [Fact]
    public async Task The_editor_dialogs_try_of_a_row_deleted_meanwhile_says_it_is_gone()
    {
        await using var database = await StartDatabaseAsync();
        var period = await OpenedAsync();
        await Fiscal.Delete(period.Id, new RowVersion(1), Token);

        var failures = await GeneratedOperations.TryRemoveAsStored<Fiscal>(period.Id, Token);
        var deleting = await Assert.ThrowsAnyAsync<NotFound>(() => GeneratedOperations.Stored<Fiscal>(period.Id, Token));

        Assert.Equal("Someone else deleted this in the meantime.", Assert.Single(failures).Message);
        Assert.Equal("Someone else deleted this in the meantime.", Assert.Single(deleting.Failures).Message);
    }

    [Fact]
    public async Task An_entry_without_a_version_runs_the_step_on_the_row_as_it_stands()
    {
        await using var database = await StartDatabaseAsync();
        var tally = Tally.Opened();
        await tally.Save(cancellationToken: Token);
        await Tally.Close(tally.Id, Token);

        var refused = await Assert.ThrowsAsync<AlreadyClosed>(() => Tally.Close(tally.Id, Token));
        var missing = await Assert.ThrowsAnyAsync<NotFound>(() => Tally.Close(Guid.NewGuid(), Token));

        Assert.Equal("This tally is already closed.", Assert.Single(refused.Failures).Message);
        Assert.StartsWith("No such tally: ", missing.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_save_tried_inside_a_dry_run_is_refused_and_writes_nothing()
    {
        await using var database = await StartDatabaseAsync();

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => GeneratedOperations.TryBuild(async () =>
        {
            var other = Fiscal.Opened("Smuggled");
            await other.Save(cancellationToken: Token);
            return Fiscal.Opened("Tried");
        }, given: null, Token));

        Assert.Contains("went to save", refused.Message, StringComparison.Ordinal);
        Assert.Empty(await database.Context.Set<Fiscal>().ToListAsync(Token));
    }

    private static async Task<Fiscal> OpenedAsync()
    {
        var period = Fiscal.Opened("October");
        await period.Save(cancellationToken: Token);
        return period;
    }

    private Task<TestDatabase> StartDatabaseAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString), _clock);
}
