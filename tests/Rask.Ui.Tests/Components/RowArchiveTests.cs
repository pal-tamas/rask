using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Rask.Core;
using Rask.Core.Messaging;
using Rask.Data;
using Rask.Values;
using Rendered = Rask.Testing.Rendered;

namespace Rask.UiTests.Components;

using static Rask.Markup;

/// <summary>A small boat a mate archives when it is out of use, and restores.</summary>
[Authorize(Roles = Mate)]
public sealed partial class Dory : Aggregate<int>
{
    /// <summary>Who writes a dory.</summary>
    public const string Mate = "Mate";

    private Dory() { }

    /// <summary>When it was archived.</summary>
    public Moment? ArchivedAt { get; }

    /// <summary>The dory's name.</summary>
    public string Name { get; private set; } = "";

    /// <summary>A dory of the name given.</summary>
    public static Task<Dory> Create(CreateRequest r) => Create<Dory>(r);

    /// <summary>Gives it another name.</summary>
    public void Rename(string name) => Name = name;

    /// <summary>Archives it.</summary>
    public new void Archive() => base.Archive();

    /// <summary>Restores it.</summary>
    public new void Restore() => base.Restore();
}

/// <summary>The dories in use, or the archived ones alone, each with its row menu.</summary>
public sealed partial class DoryListPage(bool archived) : Component
{
    private Query<List<DoryRead>> Dories => Query(() => Dory.Where(d => d.Name != "").Archived(archived));

    /// <inheritdoc />
    protected override Component? Render() =>
        Ui.Table[Ui.TableRows[(Dories.Data ?? []).Select(row => Ui.TableRow.Key(row.Id)[
            Ui.TableCell[row.Name],
            Ui.TableCell.End[Ui.RowActions.Row(row)]
        ])]];
}

/// <summary>
///     Archive and Restore of a list row's menu, over a row somebody else saved since the page read it: told once and the
///     second press goes through, as a delete is.
/// </summary>
public sealed class RowArchiveTests : IDisposable
{
    private const string ChangedMeanwhile = "Someone changed this meanwhile. We reloaded it — review it and try again.";

    private readonly InMemorySqlite _store = new();

    /// <inheritdoc />
    public void Dispose() => _store.Dispose();

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_row_changed_meanwhile_is_told_once_and_the_second_press_goes_through(bool restore)
    {
        await using var database = await StartAsync();
        using var signedIn = Current.UsePrincipal(AMate());
        using var toasts = Toast.Fake();
        var dory = await DoryAsync(restore);
        var page = Rendered.Render(new DoryListPage(archived: restore));
        await page.Settled();
        await RenamedElsewhereAsync(dory, restore);

        await page.On(Item(restore)).Click();
        var afterTheFirst = await IsArchivedAsync(database);
        await page.Settled();
        var read = page.Html;
        await page.On(Item(restore)).Click();
        await page.Settled();

        toasts.Shown(ChangedMeanwhile).Once();
        Assert.Equal(restore, afterTheFirst);
        Assert.Contains("Renamed", read, StringComparison.Ordinal);
        Assert.Equal(!restore, await IsArchivedAsync(database));
        Assert.DoesNotContain("Renamed", page.Html, StringComparison.Ordinal);
    }

    private static string Item(bool restore) => $"[data-rask-key=\"{(restore ? "restore" : "archive")}\"][role=\"menuitem\"]";

    private static async Task<int> DoryAsync(bool archived)
    {
        var dory = await Dory.Create(new() { Name = "Ada" }, TestContext.Current.CancellationToken);
        if (archived)
        {
            await Dory.Archive(dory.Id, TestContext.Current.CancellationToken);
        }

        return dory.Id;
    }

    // An archived row takes no other write: somebody else restored it, renamed it and archived it again.
    private static async Task RenamedElsewhereAsync(int dory, bool archived)
    {
        if (archived)
        {
            await Dory.Restore(dory, TestContext.Current.CancellationToken);
        }

        await Dory.Rename(dory, "Renamed", TestContext.Current.CancellationToken);
        if (archived)
        {
            await Dory.Archive(dory, TestContext.Current.CancellationToken);
        }
    }

    private static Task<bool> IsArchivedAsync(TestDatabase database) =>
        database.Context.Set<Dory>().AsNoTracking().Select(d => d.ArchivedAt != null).SingleAsync(TestContext.Current.CancellationToken);

    private static ClaimsPrincipal AMate() =>
        new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "7"), new Claim(ClaimTypes.Role, Dory.Mate)], "Test"));

    private Task<TestDatabase> StartAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_store.ConnectionString), cancellationToken: TestContext.Current.CancellationToken);
}
