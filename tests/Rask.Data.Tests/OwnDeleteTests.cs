using Microsoft.EntityFrameworkCore;

namespace Rask.Data.Tests;

/// <summary>
///     A ketch opts into deletion with a <c>Delete()</c> of its own: a pinned one is refused, a reprieved one is noted and
///     kept — it returns without <c>base.Delete()</c> — and any other goes.
/// </summary>
public sealed class Ketch : Aggregate<Guid>, IVersioned
{
    private Ketch() { } // EF materialization

    public string Name { get; private set; } = "";

    public bool Pinned { get; private set; }

    public bool Reprieved { get; private set; }

    public string Note { get; private set; } = "";

    public static Ketch Named(string name, bool pinned = false, bool reprieved = false) =>
        new() { Id = Guid.CreateVersion7(), Name = name, Pinned = pinned, Reprieved = reprieved };

    public new void Delete()
    {
        if (Pinned)
        {
            throw new PinnedKetch();
        }

        if (Reprieved)
        {
            Note = "reprieved";
            return;
        }

        base.Delete();
    }
}

/// <summary>What a pinned ketch's delete is refused with.</summary>
public sealed class PinnedKetch : Conflict
{
    public const string Said = "A pinned ketch stays.";

    public override string Sentence => Said;
}

/// <summary>Every way Rask deletes calls the aggregate's own public <c>Delete()</c>, on the concrete type.</summary>
public sealed class OwnDeleteTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_delete_entry_runs_the_aggregates_own_Delete_and_its_refusal_keeps_the_row()
    {
        await using var database = await StartDatabaseAsync();
        var pinned = Ketch.Named("Pinned", pinned: true);
        await pinned.Save(cancellationToken: Token);

        var refused = await Assert.ThrowsAsync<PinnedKetch>(() => Ketch.Delete(pinned.Id, pinned.Version, Token));

        Assert.Equal(PinnedKetch.Said, refused.Sentence);
        Assert.NotNull(await database.Load<Ketch>(pinned.Id, Token));
    }

    [Fact]
    public async Task The_aggregate_taking_entry_and_the_generated_write_run_it_too()
    {
        await using var database = await StartDatabaseAsync();
        var pinned = Ketch.Named("Pinned", pinned: true);
        var loose = Ketch.Named("Loose");
        await pinned.Save(cancellationToken: Token);
        await loose.Save(cancellationToken: Token);

        await Assert.ThrowsAsync<PinnedKetch>(() => Ketch.Delete(pinned, Token));
        await Assert.ThrowsAsync<PinnedKetch>(() => Ketch.Delete(pinned.Id, version: null, cancellationToken: Token));
        await Ketch.Delete(loose.Id, version: null, cancellationToken: Token);

        Assert.NotNull(await database.Load<Ketch>(pinned.Id, Token));
        Assert.Null(await database.Load<Ketch>(loose.Id, Token));
    }

    [Fact]
    public async Task The_dry_run_runs_it_on_a_copy_and_reports_its_refusal_with_nothing_deleted()
    {
        await using var database = await StartDatabaseAsync();
        var pinned = Ketch.Named("Pinned", pinned: true);
        var loose = Ketch.Named("Loose");
        await pinned.Save(cancellationToken: Token);
        await loose.Save(cancellationToken: Token);

        var refused = await Ketch.DryRunDelete(pinned.Id, pinned.Version, Token);
        var free = await Ketch.DryRunDelete(loose.Id, loose.Version, Token);

        Assert.Equal(PinnedKetch.Said, Assert.Single(refused).Message);
        Assert.Empty(free);
        Assert.NotNull(await database.Load<Ketch>(loose.Id, Token));
    }

    [Fact]
    public async Task A_Delete_that_returns_without_base_Delete_keeps_the_row_and_saves_what_it_changed()
    {
        await using var database = await StartDatabaseAsync();
        var reprieved = Ketch.Named("Reprieved", reprieved: true);
        await reprieved.Save(cancellationToken: Token);

        await Ketch.Delete(reprieved.Id, reprieved.Version, Token);

        var stored = await database.Load<Ketch>(reprieved.Id, Token);
        Assert.Equal(("reprieved", 1), (stored!.Note, stored.Version));
    }

    [Fact]
    public async Task Save_after_the_aggregates_own_Delete_deletes_it()
    {
        await using var database = await StartDatabaseAsync();
        var loose = Ketch.Named("Loose");
        await loose.Save(cancellationToken: Token);
        var found = await Ketch.Find(loose.Id, Token);

        found.Delete();
        await found.Save(cancellationToken: Token);

        Assert.Null(await database.Load<Ketch>(loose.Id, Token));
    }

    private Task<TestDatabase> StartDatabaseAsync() => TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));
}
