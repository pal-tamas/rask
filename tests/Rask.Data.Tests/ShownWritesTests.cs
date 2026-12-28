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

        public static ShownPage Showing(Guid id, RowVersion version)
        {
            var page = new ShownPage();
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

        public void Loaded(Type aggregate, object key, RowVersion version) => Loads.Add(((Guid)key, version));

        public void Saved(Type aggregate, object key, RowVersion version) => Saves.Add(((Guid)key, version));

        public void Refused(Type aggregate, object key, RowVersion? current) => Refusals.Add(((Guid)key, current));

        private sealed class Leaving : IDisposable
        {
            public void Dispose() => InFlow.Value = null;
        }
    }
}
