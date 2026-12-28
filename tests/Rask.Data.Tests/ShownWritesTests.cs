using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Rask.Wire;

namespace Rask.Data.Tests;

/// <summary>
///     An entry called from a page with no version is checked against the version the page showed (<see cref="IPageVersions" />):
///     a save since is refused in Rask's sentence and the page told to read it again, a row gone meanwhile is said too, the
///     page's commit is remembered, and a version the call gives, an id the page never showed and a write on no page are as
///     they always were. The page here is a stand-in for Rask.Core's, so only Rask.Data's half is under test.
/// </summary>
public sealed class ShownWritesTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_step_called_with_no_version_over_a_galleon_changed_since_the_page_showed_it_is_refused_and_the_page_reads_it_again()
    {
        await using var database = await StartDatabaseAsync();
        var id = await Made();
        var page = ShownPage.Showing(id, new RowVersion(1));
        await Galleon.Arm(id, 9, Token);

        var refused = await Assert.ThrowsAsync<Stale>(() => OnPage(page, () => Galleon.Arm(id, 30, Token)));

        Assert.Equal((true, ShownWrites.Message), (refused.Reread, refused.Sentence));
        Assert.Equal([(id, (RowVersion?)new RowVersion(2))], page.Refusals);
        Assert.Equal(9, (await database.Load<Galleon>(id, Token))!.Guns);
    }

    [Fact]
    public async Task A_model_update_with_no_version_is_checked_against_what_the_page_showed_and_its_commit_is_remembered()
    {
        await using var database = await StartDatabaseAsync();
        using var signedIn = Current.UsePrincipal(Quartermaster());
        var id = await Made();
        var page = ShownPage.Showing(id, new RowVersion(1));

        await OnPage(page, () => Galleon.Update(id, g => g.Arm(4), cancellationToken: Token));
        await Galleon.Arm(id, 9, Token);
        var refused = await Assert.ThrowsAsync<Stale>(() => OnPage(page, () => Galleon.Update(id, g => g.Arm(5), cancellationToken: Token)));

        Assert.Equal([(id, new RowVersion(2))], page.Saves);
        Assert.True(refused.Reread);
        Assert.Equal(9, (await database.Load<Galleon>(id, Token))!.Guns);
    }

    [Fact]
    public async Task A_version_the_call_gives_wins_and_its_refusal_is_the_plain_one()
    {
        await using var database = await StartDatabaseAsync();
        var id = await Made();
        await Galleon.Arm(id, 9, Token);
        var page = ShownPage.Showing(id, new RowVersion(2));

        var refused = await Assert.ThrowsAsync<Stale>(() => OnPage(page, () => Galleon.Arm(id, new RowVersion(1), 30, Token)));

        Assert.False(refused.Reread);
        Assert.Empty(page.Refusals);
    }

    [Fact]
    public async Task An_id_the_page_never_showed_is_written_unchecked_and_its_commit_remembered()
    {
        await using var database = await StartDatabaseAsync();
        var id = await Made();
        await Galleon.Arm(id, 9, Token);
        var page = ShownPage.Showing();

        await OnPage(page, () => Galleon.Arm(id, 30, Token));

        Assert.Equal(30, (await database.Load<Galleon>(id, Token))!.Guns);
        Assert.Equal([(id, new RowVersion(3))], page.Saves);
    }

    [Theory]
    [InlineData("step", ShownWrites.DeletedMeanwhileMessage)]
    [InlineData("delete", ShownWrites.DeletedAlreadyMessage)]
    [InlineData("model delete", ShownWrites.DeletedAlreadyMessage)]
    [InlineData("model update", ShownWrites.DeletedMeanwhileMessage)]
    public async Task A_write_from_a_page_over_a_galleon_deleted_meanwhile_says_so_and_the_page_reads_it_again(string write, string sentence)
    {
        await using var database = await StartDatabaseAsync();
        using var signedIn = Current.UsePrincipal(Quartermaster());
        var id = await Made();
        var page = ShownPage.Showing(id, new RowVersion(1));
        await Galleon.Delete(id, Token);

        var refused = await Assert.ThrowsAsync<RowMissing>(() => OnPage(page, () => write switch
        {
            "step" => Galleon.Arm(id, 30, Token),
            "delete" => Galleon.Delete(id, Token),
            "model delete" => Galleon.Delete(id, version: null, db: null, cancellationToken: Token),
            _ => Galleon.Update(id, g => g.Arm(5), cancellationToken: Token),
        }));

        Assert.Equal((true, sentence), (refused.Reread, refused.Sentence));
        Assert.Equal([(id, (RowVersion?)null)], page.Refusals);
    }

    // TA, 2026-12-28: the row menu's try said "Nincs ilyen …" and its delete "Ezt közben valaki már törölte." of one row.
    [Theory]
    [InlineData("en", "Someone deleted this in the meantime.")]
    [InlineData("hu", "Ezt közben valaki már törölte.")]
    public async Task A_try_of_the_delete_says_of_a_shown_galleon_that_is_gone_what_the_delete_says(string language, string sentence)
    {
        await using var database = await StartDatabaseAsync();
        using var signedIn = Current.UsePrincipal(Quartermaster());
        using var reader = Reading(language);
        var id = await Made();
        var page = ShownPage.Showing(id, new RowVersion(1));
        await Galleon.Delete(id, Token);

        var tried = await Tries(page, id);
        var toldByATry = page.Refusals.Count;
        var deleted = await Assert.ThrowsAsync<RowMissing>(() => OnPage(page, () => Galleon.Delete(id, Token)));

        Assert.All(tried, said => Assert.Equal(sentence, said));
        Assert.Equal((sentence, 0), (deleted.Sentence, toldByATry));
    }

    [Fact]
    public async Task A_try_of_the_delete_of_an_id_the_page_never_showed_says_there_is_no_such_galleon()
    {
        await using var database = await StartDatabaseAsync();

        IReadOnlyList<Rask.Wire.FieldFailure> onPage = [];
        await OnPage(ShownPage.Showing(), async () => onPage = await Galleon.DryRunDelete(Guid.NewGuid(), Token));
        var offPage = await Galleon.DryRunDelete(Guid.NewGuid(), Token);

        Assert.Equal(["No such galleon.", "No such galleon."], onPage.Concat(offPage).Select(static f => f.Message));
    }

    // A reader of `language`, in an app that names its languages.
    private static Reader Reading(string language) => new(language);

    private sealed class Reader : IDisposable
    {
        private readonly System.Globalization.CultureInfo _before = System.Globalization.CultureInfo.CurrentUICulture;
        private readonly IDisposable _cultures = Rask.Core.Globalization.RaskCulture.UseInFlow(true);

        public Reader(string language) => System.Globalization.CultureInfo.CurrentUICulture = System.Globalization.CultureInfo.GetCultureInfo(language);

        public void Dispose()
        {
            System.Globalization.CultureInfo.CurrentUICulture = _before;
            _cultures.Dispose();
        }
    }

    // Each way a delete is tried: as it stands, at a version, and as an editor's Delete asks.
    private static async Task<List<string>> Tries(ShownPage page, Guid id)
    {
        var said = new List<string>();
        await OnPage(page, async () => said.AddRange((await Galleon.DryRunDelete(id, Token)).Select(static f => f.Message)));
        await OnPage(page, async () => said.AddRange((await Galleon.DryRunDelete(id, new RowVersion(1), Token)).Select(static f => f.Message)));
        await OnPage(page, async () => said.AddRange((await GeneratedOperations.TryRemoveAsStored<Galleon>(id, Token)).Select(static f => f.Message)));
        Assert.Equal(3, said.Count);
        return said;
    }

    [Theory]
    [InlineData("delete")]
    [InlineData("model delete")]
    [InlineData("delete in hand")]
    public async Task A_delete_from_a_page_over_a_galleon_changed_since_tells_the_reader_once_and_the_next_press_deletes_it(string write)
    {
        await using var database = await StartDatabaseAsync();
        using var signedIn = Current.UsePrincipal(Quartermaster());
        var id = await Made();
        var held = await Galleon.Find(id, Token);
        var page = ShownPage.Showing(id, new RowVersion(1));
        await Galleon.Arm(id, 9, Token);

        var refused = await Assert.ThrowsAsync<Stale>(() => OnPage(page, () => Deleted(write, held)));
        var afterTheFirst = await Galleon.FindOrDefault(id, Token);
        await OnPage(page, () => Deleted(write, held));

        Assert.Equal((true, ShownWrites.Message), (refused.Reread, refused.Sentence));
        Assert.NotNull(afterTheFirst);
        Assert.Equal(1, page.Tellings);
        Assert.Null(await Galleon.FindOrDefault(id, Token));
    }

    [Theory]
    [InlineData("delete")]
    [InlineData("model delete")]
    [InlineData("delete in hand")]
    public async Task A_delete_from_a_page_that_still_shows_what_is_stored_deletes_it_at_once_though_the_version_moved(string write)
    {
        await using var database = await StartDatabaseAsync();
        using var signedIn = Current.UsePrincipal(Quartermaster());
        var id = await Made();
        var held = await Galleon.Find(id, Token);
        var page = ShownPage.Showing(id, new RowVersion(1), stillShows: static stored => ((Galleon)stored).Guns == 9);
        await Galleon.Arm(id, 9, Token);

        await OnPage(page, () => Deleted(write, held));

        Assert.Equal(0, page.Tellings);
        Assert.Null(await Galleon.FindOrDefault(id, Token));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_delete_in_a_transaction_of_the_page_goes_when_nothing_shown_changed_and_tells_the_reader_when_something_did(bool stillShows)
    {
        await using var database = await StartDatabaseAsync();
        using var signedIn = Current.UsePrincipal(Quartermaster());
        var id = await Made();
        var page = ShownPage.Showing(id, new RowVersion(1), _ => stillShows);
        await Galleon.Arm(id, 9, Token);

        var refused = await Record.ExceptionAsync(() => OnPage(page, () => Db.Transaction(() => Galleon.Delete(id, Token))));

        Assert.Equal(stillShows ? null : true, (refused as Stale)?.Reread);
        Assert.Equal(stillShows ? 0 : 1, page.Tellings);
        Assert.Equal(stillShows, await Galleon.FindOrDefault(id, Token) is null);
    }

    [Fact]
    public async Task A_delete_at_a_version_the_call_gives_is_strict_on_a_page_and_so_is_one_in_hand_on_no_page()
    {
        await using var database = await StartDatabaseAsync();
        using var signedIn = Current.UsePrincipal(Quartermaster());
        var id = await Made();
        var held = await Galleon.Find(id, Token);
        var page = ShownPage.Showing(id, new RowVersion(1), stillShows: static _ => true);
        await Galleon.Arm(id, 9, Token);

        var given = await Assert.ThrowsAsync<Stale>(() => OnPage(page, () => Galleon.Delete(id, new RowVersion(1), Token)));
        var offPage = await Assert.ThrowsAsync<Stale>(() => Galleon.Delete(held, Token));

        Assert.Equal((false, false, 0), (given.Reread, offPage.Reread, page.Tellings));
        Assert.NotNull(await Galleon.FindOrDefault(id, Token));
    }

    [Fact]
    public async Task A_load_on_a_page_is_noted_and_a_write_on_no_page_is_checked_from_its_own_load_as_before()
    {
        await using var database = await StartDatabaseAsync();
        var id = await Made();
        var page = ShownPage.Showing();

        await OnPage(page, () => Galleon.FindOrDefault(id, Token));
        var loaded = await Galleon.Find(id, Token);
        await Galleon.Arm(id, 9, Token);
        loaded.Arm(30);
        var refused = await Assert.ThrowsAsync<Stale>(() => loaded.Save(cancellationToken: Token));

        Assert.Equal([(id, new RowVersion(1))], page.Loads);
        Assert.False(refused.Reread);
    }

    private static Task Deleted(string write, Galleon held) => write switch
    {
        "delete" => Galleon.Delete(held.Id, Token),
        "model delete" => Galleon.Delete(held.Id, version: null, db: null, cancellationToken: Token),
        _ => Galleon.Delete(held, Token),
    };

    // The galleon's Update is the quartermaster's (CrudModels).
    private static ClaimsPrincipal Quartermaster() =>
        new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()), new Claim(ClaimTypes.Role, "Quartermaster")], "Test"));

    private static async Task<Guid> Made()
    {
        var galleon = Galleon.Built("Revenge", 12);
        await galleon.Save(cancellationToken: Token);
        return galleon.Id;
    }

    // The page is read where the write is called, before its first await: the flow carries it there and no further.
    private static async Task OnPage(ShownPage page, Func<Task> write)
    {
        using (ShownPage.Use(page))
        {
            await write();
        }
    }

    private Task<TestDatabase> StartDatabaseAsync() => TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));

    /// <summary>What a page showed of the galleons, by id, and what it was told.</summary>
    internal sealed class ShownPage : IPageVersions
    {
        private static readonly AsyncLocal<ShownPage?> InFlow = new();
        private static readonly Lock Gate = new();
        private static bool _installed;

        private readonly Dictionary<Guid, RowVersion> _shown = [];

        public static ShownPage Showing() => new();

        public static ShownPage Showing(Guid id, RowVersion version, Func<object, bool>? stillShows = null)
        {
            var page = new ShownPage { StillShows = stillShows ?? (static _ => false) };
            page._shown[id] = version;
            return page;
        }

        public List<(Guid, RowVersion)> Loads { get; } = [];

        public List<(Guid, RowVersion)> Saves { get; } = [];

        public List<(Guid, RowVersion?)> Refusals { get; } = [];

        // Put in front of Rask.Core's own once for the process, so every other test's flow is answered as before.
        public static IDisposable Use(ShownPage page)
        {
            lock (Gate)
            {
                if (!_installed)
                {
                    Rask.Core.Live.PageReads.Register();
                    var core = PageVersions.Resolve;
                    PageVersions.Resolve = () => InFlow.Value ?? core?.Invoke();
                    _installed = true;
                }
            }

            InFlow.Value = page;
            return new Leaving();
        }

        public RowVersion? Shown(Type aggregate, Type? face, object key) => key is Guid id && _shown.TryGetValue(id, out var version) ? version : null;

        public IShownAggregate? ShownToDelete(Type aggregate, Type? face, object key, RowVersion? held) =>
            (Shown(aggregate, face, key) ?? held) is { } version ? new ShownRow(this, (Guid)key, version) : null;

        public void Loaded(Type aggregate, object key, RowVersion version, object? read = null) => Loads.Add(((Guid)key, version));

        public void Saved(Type aggregate, object key, RowVersion version) => Saves.Add(((Guid)key, version));

        public void Refused(Type aggregate, object key, RowVersion? current) => Refusals.Add(((Guid)key, current));

        /// <summary>What the page answers when it is asked whether all it shows still stands; asked each time.</summary>
        public Func<object, bool> StillShows { get; init; } = static _ => false;

        /// <summary>How often the reader was told.</summary>
        public int Tellings { get; private set; }

        private sealed class ShownRow(ShownPage page, Guid id, RowVersion version) : IShownAggregate
        {
            public RowVersion Version => version;

            public Task<bool> StillShows(object stored, RowVersion version) => Task.FromResult(page.StillShows(stored));

            public void Told(object stored, RowVersion version)
            {
                page.Tellings++;
                page._shown[id] = version;
            }
        }

        private sealed class Leaving : IDisposable
        {
            public void Dispose() => InFlow.Value = null;
        }
    }
}
