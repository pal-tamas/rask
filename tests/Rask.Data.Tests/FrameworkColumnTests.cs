using Microsoft.EntityFrameworkCore;

namespace Rask.Data.Tests;

// An aggregate that has every framework column: the stamps it declares, the Version and DeletedAt of its base.
public sealed class Memo : Aggregate<Guid>, IUpdatable, ISoftDeletes
{
    public global::Rask.Values.Timestamp CreatedAt { get; }
    public global::Rask.Values.Timestamp UpdatedAt { get; }

    private Memo() { } // EF materialization

    public string Text { get; private set; } = "";

    public static Memo Write(string text) => new() { Text = text };

    public void Edit(string text) => Text = text;
}

// An entity has the CreatedAt/UpdatedAt it declares, get-only; every Aggregate<TId> has a Version, and DeletedAt where it
// soft-deletes — readable, and written only by the framework.
public sealed class FrameworkColumnTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    [Fact]
    public async Task An_aggregate_that_says_nothing_deletes_for_real()
    {
        await using var database = await StartDatabaseAsync();

        // The default is HARD: no column, no query filter, and Delete removes the row. An aggregate
        // that wants the row kept says so — see Memo, which says ISoftDeletes.
        var receipt = database.Context.Model.FindEntityType(typeof(Receipt))!;
        Assert.Null(receipt.FindProperty(Columns.DeletedAt));
        Assert.Empty(receipt.GetDeclaredQueryFilters());

        // And the version token is still there, because that default did NOT move.
        Assert.NotNull(receipt.FindProperty(Columns.Version));

        var kept = Receipt.Saying("keep");
        await kept.Save(cancellationToken: TestContext.Current.CancellationToken);
        var gone = Receipt.Saying("go");
        await gone.Save(cancellationToken: TestContext.Current.CancellationToken);

        await Receipt.Delete(gone.Id, cancellationToken: TestContext.Current.CancellationToken);

        // Gone means gone: not hidden by a filter, actually absent from the table.
        Assert.Null(await database.Load<Receipt>(gone.Id, TestContext.Current.CancellationToken));
        Assert.Equal(0, await Receipt.IgnoreQueryFilters().Count(r => r.Id == gone.Id, TestContext.Current.CancellationToken));
        Assert.NotNull(await database.Load<Receipt>(kept.Id, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task An_entity_that_narrows_its_Stamps_maps_only_what_it_asked_for()
    {
        await using var database = await StartDatabaseAsync();

        var ledger = database.Context.Model.FindEntityType(typeof(AppendOnlyLedger))!;

        // The point of naming only Created: an append-only table has nothing an UpdatedAt could mean.
        Assert.NotNull(ledger.FindProperty(Columns.CreatedAt));
        Assert.Null(ledger.FindProperty(Columns.UpdatedAt));

        // And a neighbour that names Timestamps keeps both.
        var memo = database.Context.Model.FindEntityType(typeof(Memo))!;
        Assert.NotNull(memo.FindProperty(Columns.CreatedAt));
        Assert.NotNull(memo.FindProperty(Columns.UpdatedAt));
    }

    [Fact]
    public async Task Every_aggregate_maps_the_framework_columns_as_ordinary_properties()
    {
        await using var database = await StartDatabaseAsync();

        var memo = database.Context.Model.FindEntityType(typeof(Memo))!;

        foreach (var column in new[] { Columns.CreatedAt, Columns.UpdatedAt, Columns.DeletedAt, Columns.Version })
        {
            var property = memo.FindProperty(column);
            Assert.NotNull(property);
            Assert.False(property.IsShadowProperty(), $"{column} should be a real property of Memo");
        }

        Assert.True(memo.FindProperty(Columns.Version)!.IsConcurrencyToken);
        Assert.NotNull(memo.GetDeclaredQueryFilters().SingleOrDefault());
    }

    [Fact]
    public async Task An_insert_and_an_update_stamp_the_timestamps_and_bump_the_version()
    {
        var start = new DateTimeOffset(2026, 3, 1, 12, 0, 0, TimeSpan.Zero);
        var clock = new ManualClock(start);
        await using var database = await StartDatabaseAsync(clock);

        var memo = Memo.Write("once");
        database.Context.Add(memo);
        await database.Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        Assert.Equal(start.UtcDateTime, memo.CreatedAt.Utc.UtcDateTime);
        Assert.Equal(start.UtcDateTime, memo.UpdatedAt.Utc.UtcDateTime);
        Assert.Equal(1, memo.Version.Value);

        clock.UtcNow = start.AddHours(1);
        memo.Edit("twice");
        await database.Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var stored = (await database.Load<Memo>(memo.Id, TestContext.Current.CancellationToken))!;
        Assert.Equal("twice", stored.Text);
        Assert.Equal(start.UtcDateTime, stored.CreatedAt.Utc.UtcDateTime);
        Assert.Equal(start.AddHours(1).UtcDateTime, stored.UpdatedAt.Utc.UtcDateTime);
        Assert.Equal(2, stored.Version.Value);
    }

    [Fact]
    public async Task A_save_that_changes_nothing_touches_neither_the_stamps_nor_the_version()
    {
        var start = new DateTimeOffset(2026, 3, 1, 12, 0, 0, TimeSpan.Zero);
        var clock = new ManualClock(start);
        await using var database = await StartDatabaseAsync(clock);
        var memo = Memo.Write("once");
        database.Context.Add(memo);
        await database.Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        clock.UtcNow = start.AddHours(1);
        memo.Edit("once");
        await database.Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var stored = (await database.Load<Memo>(memo.Id, TestContext.Current.CancellationToken))!;
        Assert.Equal((start.UtcDateTime, start.UtcDateTime, 1), (stored.CreatedAt.Utc.UtcDateTime, stored.UpdatedAt.Utc.UtcDateTime, stored.Version.Value));
    }

    [Fact]
    public async Task A_protected_and_a_private_stamp_are_columns_stamped_like_public_ones()
    {
        var start = new DateTimeOffset(2026, 3, 1, 12, 0, 0, TimeSpan.Zero);
        var clock = new ManualClock(start);
        await using var database = await StartDatabaseAsync(clock);
        var note = KeptNote.Saying("once");
        database.Context.Add(note);
        await database.Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        clock.UtcNow = start.AddHours(1);
        note.Say("twice");
        await database.Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var entry = database.Context.Entry(note);
        Assert.Equal(start.UtcDateTime, ((Rask.Values.Timestamp)entry.Property(Columns.CreatedAt).CurrentValue!).Utc.UtcDateTime);
        Assert.Equal(start.AddHours(1).UtcDateTime, ((Rask.Values.Timestamp)entry.Property(Columns.UpdatedAt).CurrentValue!).Utc.UtcDateTime);
    }

    [Fact]
    public async Task A_delete_stamps_DeletedAt_and_the_filter_hides_the_row()
    {
        await using var database = await StartDatabaseAsync();

        var memo = Memo.Write("doomed");
        database.Context.Add(memo);
        await database.Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        database.Context.Remove(memo);
        await database.Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        Assert.Equal(0, await Memo.Count(TestContext.Current.CancellationToken));
        var deleted = Assert.Single(await Memo.IgnoreQueryFilters());
        Assert.NotNull(deleted.DeletedAt);
    }

    private Task<TestDatabase> StartDatabaseAsync(TimeProvider? clock = null) =>
        TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString), clock);
}

/// <summary>A note that keeps its stamps to itself: protected and private, columns all the same.</summary>
public class KeptNote : Aggregate<Guid>
{
    protected KeptNote() { } // EF materialization

    protected global::Rask.Values.Timestamp CreatedAt { get; }

#pragma warning disable S1144 // nothing in the class reads it: Rask stamps it, the test reads the column
    private global::Rask.Values.Timestamp UpdatedAt { get; }
#pragma warning restore S1144

    public string Text { get; private set; } = "";

    public static KeptNote Saying(string text) => new() { Text = text };

    public void Say(string text) => Text = text;
}

/// <summary>An append-only table: written once, never changed, so it declares no <c>UpdatedAt</c>.</summary>
public sealed class AppendOnlyLedger : Entity<long>
{
    public global::Rask.Values.Timestamp CreatedAt { get; }

    /// <summary>What was recorded.</summary>
    public string Line { get; private set; } = "";
}

/// <summary>An aggregate that names what a CRUD table carries: timestamps, a version, a model, a delete.</summary>
public sealed class Receipt : Aggregate<Guid>, IUpdatable, IDeletable
{
    public global::Rask.Values.Timestamp CreatedAt { get; }
    public global::Rask.Values.Timestamp UpdatedAt { get; }

    /// <summary>What the receipt says.</summary>
    public string Text { get; private set; } = "";

    /// <summary>Sets the text.</summary>
    /// <param name="text">The new text.</param>
    public void Note(string text) => Text = text;

    /// <summary>A receipt that says <paramref name="text" />.</summary>
    /// <param name="text">What it says.</param>
    public static Receipt Saying(string text) => new() { Text = text };
}
