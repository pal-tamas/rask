using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Rask.Core;
using Rask.Core.Messaging;
using Rask.Core.Querying;
using Rask.Testing;

#pragma warning disable RASK014 // the pages below are each a test's root, built with their crate's id

namespace Rask.Providers.E2E.Tests;

using static Rask.Markup;

/// <summary>A crate two pages show: relabelled by a custom step, and deleted.</summary>
public sealed class ShownCrate : Aggregate<int>
{
    public string Label { get; private set; } = "";

    public static ShownCrate Labelled(string label) => new() { Label = label };

    public int Checks { get; private set; }

    public void Relabel(string label) => Label = label;

    public void Check() => Checks++;

    public new void Delete() => base.Delete();
}

public sealed class ShownCrateDbContext(DbContextOptions<ShownCrateDbContext> options) : DbContext(options)
{
    public const string Schema = "rask_shown_versions";

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Database.IsSqlite() ? null : Schema);
        modelBuilder.Entity<ShownCrate>();
        modelBuilder.ApplyRaskConventions(this);
    }
}

/// <summary>
///     A page checks what it showed: an entry its event calls with no version is checked against the version the page
///     showed — two pages over one crate, the second save refused and its page reading the crate again — on every provider.
///     An id the page never showed, a version the call gave, and a write made on no page are as they always were.
/// </summary>
public abstract class ShownVersionParityTests(ProviderLeg leg) : ParityTests<ShownCrateDbContext>(leg)
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    private protected override ShownCrateDbContext Open() => Leg.Open<ShownCrateDbContext>(o => new ShownCrateDbContext(o));

    [Fact]
    public async Task Of_two_pages_over_one_crate_the_second_save_is_refused_with_the_formal_sentence_and_its_page_reads_it_again()
    {
        RequireServer();
        using var toasts = Toast.Fake();

        var (refusedOnce, stored, shownAfter, savedOnRetry) = await OnTheSurface(async () =>
        {
            var id = await Made("A");
            var first = Rendered.Render(new CratePage(id, "first"));
            var second = Rendered.Render(new CratePage(id, "second"));
            await Until(first, "A");
            await Until(second, "A");

            await first.Click("Relabel");
            await second.Click("Relabel");
            var refused = toasts.Shown(ShownWrites.Message).Count;
            var label = (await ShownCrate.Find(id, Ct)).Label;
            await Until(second, "first");
            var shown = second.Html;
            await second.Click("Relabel");
            return (refused, label, shown, (await ShownCrate.Find(id, Ct)).Label);
        });

        Assert.Equal(1, refusedOnce);
        Assert.Equal("first", stored);
        Assert.Contains(">first<", shownAfter, StringComparison.Ordinal);
        Assert.Equal("second", savedOnRetry);
    }

    [Fact]
    public async Task Of_two_pages_over_one_crate_projected_with_its_version_the_second_save_is_refused_and_its_page_reads_it_again()
    {
        RequireServer();
        using var toasts = Toast.Fake();

        var (refusedOnce, stored, shownAfter) = await OnTheSurface(async () =>
        {
            // The read faces on this leg too, as a host points them beside the writes (Db.Reset forgets both).
            ReadDb.Configure(() => Leg.Open<RaskReadDbContext>(o => new RaskReadDbContext(o)));
            var id = await Made("A");
            var first = Rendered.Render(new ProjectedCratePage(id, "first"));
            var second = Rendered.Render(new ProjectedCratePage(id, "second"));
            await Until(first, "A");
            await Until(second, "A");

            await first.Click("Relabel");
            await second.Click("Relabel");
            var refused = toasts.Shown(ShownWrites.Message).Count;
            var label = (await ShownCrate.Find(id, Ct)).Label;
            await Until(second, "first");
            return (refused, label, second.Html);
        });

        Assert.Equal(1, refusedOnce);
        Assert.Equal("first", stored);
        Assert.Contains(">first<", shownAfter, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_custom_step_called_without_a_version_from_a_page_that_loaded_its_crate_by_hand_is_refused_and_reloads_on_the_readers_word()
    {
        RequireServer();
        using var toasts = Toast.Fake();

        var (keptLabel, refused, reloadedLabel, saved) = await OnTheSurface(async () =>
        {
            var id = await Made("A");
            var editor = new CrateEditor(id);
            var page = Rendered.Render(editor);
            await Until(page, "A");
            await ShownCrate.Relabel(id, "elsewhere", Ct);

            await page.Click("Save");
            var kept = editor.Label;
            var toast = LastToast(toasts);
            await toast.Action!.Run.Invoke();
            await Until(page, "elsewhere");
            await page.Click("Save");
            return (kept, toast.Message, editor.Label, (await ShownCrate.Find(id, Ct)).Label);
        });

        Assert.Equal("A", keptLabel);
        Assert.Equal(ShownWrites.Message, refused);
        Assert.Equal("elsewhere", reloadedLabel);
        Assert.Equal("elsewhere!", saved);
    }

    [Fact]
    public async Task An_id_the_page_never_showed_is_written_unchecked()
    {
        RequireServer();
        using var toasts = Toast.Fake();

        var label = await OnTheSurface(async () =>
        {
            var shown = await Made("A");
            var other = await Made("B");
            var page = Rendered.Render(new CratePage(shown, "page", other));
            await Until(page, "A");
            await ShownCrate.Relabel(other, "moved on", Ct);

            await page.Click("Relabel");

            return (await ShownCrate.Find(other, Ct)).Label;
        });

        Assert.Equal("page", label);
        Assert.Equal(0, toasts.Shown(ShownWrites.Message).Count);
    }

    [Fact]
    public async Task A_version_the_call_gives_wins_over_the_one_the_page_showed()
    {
        RequireServer();
        using var toasts = Toast.Fake();

        var label = await OnTheSurface(async () =>
        {
            var id = await Made("A");
            await ShownCrate.Relabel(id, "B", Ct);
            var page = Rendered.Render(new CratePage(id, "page", given: new RowVersion(1)));
            await Until(page, "B");

            await page.Click("Relabel");

            return (await ShownCrate.Find(id, Ct)).Label;
        });

        Assert.Equal("B", label);
        toasts.Shown(StaleWrite.Message).Once();
        Assert.Equal(0, toasts.Shown(ShownWrites.Message).Count);
    }

    [Fact]
    public async Task A_job_is_checked_from_its_own_load_to_its_own_save()
    {
        RequireServer();

        var (refused, label) = await OnTheSurface(async () =>
        {
            var id = await Made("A");
            var loaded = await ShownCrate.Find(id, Ct);
            await ShownCrate.Relabel(id, "meanwhile", Ct);
            loaded.Relabel("job");

            var stale = await Assert.ThrowsAsync<Stale>(() => loaded.Save(cancellationToken: Ct));

            return (stale, (await ShownCrate.Find(id, Ct)).Label);
        });

        Assert.False(refused.Reread);
        Assert.Equal("meanwhile", label);
    }

    [Fact]
    public async Task A_write_made_on_no_page_after_a_page_showed_an_older_version_saves_as_it_always_did()
    {
        RequireServer();

        var label = await OnTheSurface(async () =>
        {
            var id = await Made("A");
            var page = Rendered.Render(new CratePage(id, "page"));
            await Until(page, "A");
            await ShownCrate.Relabel(id, "B", Ct);

            await ShownCrate.Relabel(id, "test", Ct);

            return (await ShownCrate.Find(id, Ct)).Label;
        });

        Assert.Equal("test", label);
    }

    [Fact]
    public async Task A_delete_from_a_page_after_another_page_deleted_the_crate_says_so_and_the_page_shows_it_gone()
    {
        RequireServer();
        using var toasts = Toast.Fake();

        var (said, shown) = await OnTheSurface(async () =>
        {
            var id = await Made("A");
            var first = Rendered.Render(new CratePage(id, "first"));
            var second = Rendered.Render(new CratePage(id, "second"));
            await Until(first, "A");
            await Until(second, "A");

            await first.Click("Delete");
            await second.Click("Delete");
            await Until(second, "gone");

            return (toasts.Shown(ShownWrites.DeletedAlreadyMessage).Count, second.Html);
        });

        Assert.Equal(1, said);
        Assert.Contains(">gone<", shown, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_delete_of_a_row_somebody_relabelled_since_the_list_showed_it_is_refused_once_and_then_deletes_it()
    {
        RequireServer();
        using var toasts = Toast.Fake();

        var (afterTheFirst, afterTheSecond) = await OnTheSurface(async () =>
        {
            var (id, page) = await Listed("A");
            await ShownCrate.Relabel(id, "elsewhere", Ct);

            await page.Click("Delete");
            var first = (await ShownCrate.FindOrDefault(id, Ct))?.Label;
            await Until(page, "elsewhere");
            await page.Click("Delete");

            return (first, await ShownCrate.FindOrDefault(id, Ct));
        });

        Assert.Equal("elsewhere", afterTheFirst);
        Assert.Null(afterTheSecond);
        toasts.Shown(ShownWrites.Message).Once();
    }

    [Fact]
    public async Task A_delete_of_a_row_whose_shown_columns_nobody_changed_deletes_it_on_the_first_press()
    {
        RequireServer();
        using var toasts = Toast.Fake();

        var stored = await OnTheSurface(async () =>
        {
            var (id, page) = await Listed("A");
            await ShownCrate.Check(id, Ct);

            await page.Click("Delete");

            return await ShownCrate.FindOrDefault(id, Ct);
        });

        Assert.Null(stored);
        toasts.Shown(ShownWrites.Message).Never();
    }

    [Fact]
    public async Task A_delete_of_the_crate_in_hand_somebody_relabelled_meanwhile_is_refused_once_and_then_deletes_it()
    {
        RequireServer();
        using var toasts = Toast.Fake();

        var (afterTheFirst, afterTheSecond) = await OnTheSurface(async () =>
        {
            var id = await Made("A");
            var page = await Held(id);
            await ShownCrate.Relabel(id, "elsewhere", Ct);

            await page.Click("Delete");
            var first = (await ShownCrate.FindOrDefault(id, Ct))?.Label;
            await page.Click("Delete");

            return (first, await ShownCrate.FindOrDefault(id, Ct));
        });

        Assert.Equal("elsewhere", afterTheFirst);
        Assert.Null(afterTheSecond);
        toasts.Shown(ShownWrites.Message).Once();
    }

    [Fact]
    public async Task A_delete_of_the_crate_in_hand_that_stands_as_it_was_loaded_deletes_it_on_the_first_press()
    {
        RequireServer();
        using var toasts = Toast.Fake();

        var stored = await OnTheSurface(async () =>
        {
            var id = await Made("A");
            var page = await Held(id);
            await ShownCrate.Relabel(id, "elsewhere", Ct);
            await ShownCrate.Relabel(id, "A", Ct);

            await page.Click("Delete");

            return await ShownCrate.FindOrDefault(id, Ct);
        });

        Assert.Null(stored);
        toasts.Shown(ShownWrites.Message).Never();
        toasts.Shown(StaleWrite.Message).Never();
    }

    [Fact]
    public async Task A_delete_at_a_version_the_call_gives_stays_strict_at_every_press()
    {
        RequireServer();
        using var toasts = Toast.Fake();

        var stored = await OnTheSurface(async () =>
        {
            var id = await Made("A");
            var page = await Held(id);
            await ShownCrate.Check(id, Ct);

            await page.Click("Delete at 1");
            await page.Click("Delete at 1");

            return await ShownCrate.FindOrDefault(id, Ct);
        });

        Assert.NotNull(stored);
        Assert.Equal(2, toasts.Shown(StaleWrite.Message).Count);
        toasts.Shown(ShownWrites.Message).Never();
    }

    [Fact]
    public async Task A_change_from_a_page_after_another_page_deleted_the_crate_says_so_and_the_page_shows_it_gone()
    {
        RequireServer();
        using var toasts = Toast.Fake();

        var (said, shown) = await OnTheSurface(async () =>
        {
            var id = await Made("A");
            var first = Rendered.Render(new CratePage(id, "first"));
            var second = Rendered.Render(new CratePage(id, "second"));
            await Until(first, "A");
            await Until(second, "A");

            await first.Click("Delete");
            await second.Click("Relabel");
            await Until(second, "gone");

            return (toasts.Shown(ShownWrites.DeletedMeanwhileMessage).Count, second.Html);
        });

        Assert.Equal(1, said);
        Assert.Contains(">gone<", shown, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_delete_or_a_change_on_no_page_of_a_crate_deleted_already_is_refused_as_not_found_as_before()
    {
        RequireServer();

        var (deleted, changed) = await OnTheSurface(async () =>
        {
            var id = await Made("A");
            await ShownCrate.Delete(id);

            var delete = await Assert.ThrowsAnyAsync<NotFound>(() => ShownCrate.Delete(id, Ct));
            var change = await Assert.ThrowsAnyAsync<NotFound>(() => ShownCrate.Relabel(id, "B", Ct));

            return (delete, change);
        });

        Assert.False(deleted is RowMissing { Reread: true });
        Assert.False(changed is RowMissing { Reread: true });
    }

    [Theory]
    [InlineData(InTransaction.Delete)]
    [InlineData(InTransaction.DeleteNested)]
    [InlineData(InTransaction.Relabel)]
    public async Task A_refusal_inside_the_apps_transaction_reads_the_page_again_only_once_it_has_rolled_back(InTransaction press)
    {
        RequireServer();
        using var toasts = Toast.Fake();

        var (early, labels) = await OnTheSurface(async () =>
        {
            var (id, other, crates, page) = await Two();
            await ShownCrate.Relabel(id, "elsewhere", Ct);

            await page.Click(press.ToString());
            await Until(page, "elsewhere");

            return (crates.ReadsWhileOpen, await Labels(id, other));
        });

        Assert.Equal(0, early);
        Assert.Equal(["elsewhere", "B"], labels);
        toasts.Shown(ShownWrites.Message).Once();
    }

    [Fact]
    public async Task A_refusal_the_app_catches_inside_its_transaction_reads_the_page_again_once_the_rest_is_committed()
    {
        RequireServer();
        using var toasts = Toast.Fake();

        var (early, labels) = await OnTheSurface(async () =>
        {
            var (id, other, crates, page) = await Two();
            await ShownCrate.Relabel(id, "elsewhere", Ct);

            await page.Click(nameof(InTransaction.DeleteCaught));
            await Until(page, "elsewhere");
            await Until(page, "moved");

            return (crates.ReadsWhileOpen, await Labels(id, other));
        });

        Assert.Equal(0, early);
        Assert.Equal(["elsewhere", "moved"], labels);
        toasts.Shown(ShownWrites.Message).Never();
    }

    [Fact]
    public async Task A_delete_inside_the_apps_transaction_of_a_row_deleted_already_says_so_and_the_page_shows_it_gone_after()
    {
        RequireServer();
        using var toasts = Toast.Fake();

        var (early, labels, gone) = await OnTheSurface(async () =>
        {
            var (id, other, crates, page) = await Two();
            await ShownCrate.Delete(id, Ct);

            await page.Click(nameof(InTransaction.Delete));
            await Until(page, static html => !html.Contains(">A<", StringComparison.Ordinal));

            return (crates.ReadsWhileOpen, await Labels(other), page.Html);
        });

        Assert.Equal(0, early);
        Assert.Equal(["B"], labels);
        Assert.Contains(">B<", gone, StringComparison.Ordinal);
        toasts.Shown(ShownWrites.DeletedAlreadyMessage).Once();
    }

    [Theory]
    [InlineData(InTransaction.Delete)]
    [InlineData(InTransaction.DeleteNested)]
    public async Task A_delete_inside_the_apps_transaction_of_a_row_whose_version_alone_moved_goes_on_the_first_press(InTransaction press)
    {
        RequireServer();
        using var toasts = Toast.Fake();

        var (stored, labels) = await OnTheSurface(async () =>
        {
            var (id, other, _, page) = await Two();
            await ShownCrate.Check(id, Ct);

            await page.Click(press.ToString());

            return (await ShownCrate.FindOrDefault(id, Ct), await Labels(other));
        });

        Assert.Null(stored);
        Assert.Equal(["moved"], labels);
        toasts.Shown(ShownWrites.Message).Never();
    }

    [Fact]
    public async Task A_save_the_apps_transaction_rolled_back_is_no_version_the_page_checks_its_next_save_against()
    {
        RequireServer();
        using var toasts = Toast.Fake();

        var labels = await OnTheSurface(async () =>
        {
            var (id, other, _, page) = await Two();

            await page.Click(nameof(InTransaction.RelabelThenRefuse));
            await page.Click(nameof(InTransaction.Relabel));

            return await Labels(id, other);
        });

        Assert.Equal(["page", "moved"], labels);
        toasts.Shown(ShownWrites.Message).Never();
    }

    private static async Task<string[]> Labels(params int[] ids)
    {
        List<string> labels = [];
        foreach (var id in ids)
        {
            labels.Add((await ShownCrate.Find(id, Ct)).Label);
        }

        return [.. labels];
    }

    // Two crates on one page whose presses write the second one first, in a transaction of the app's own.
    private async Task<(int Id, int Other, TwoCratesPage Crates, Rendered Page)> Two()
    {
        ReadDb.Configure(() => Leg.Open<RaskReadDbContext>(o => new RaskReadDbContext(o)));
        var (id, other) = (await Made("A"), await Made("B"));
        var crates = new TwoCratesPage(id, other);
        var page = Rendered.Render(crates);
        await Until(page, "A");
        return (id, other, crates, page);
    }

    // A list whose rows are projected, showing one crate.
    private async Task<(int Id, Rendered Page)> Listed(string label)
    {
        ReadDb.Configure(() => Leg.Open<RaskReadDbContext>(o => new RaskReadDbContext(o)));
        var id = await Made(label);
        var page = Rendered.Render(new ProjectedCratePage(id, "page"));
        await Until(page, label);
        return (id, page);
    }

    private static async Task<Rendered> Held(int id)
    {
        var page = Rendered.Render(new CrateHolder(id));
        await Until(page, "Delete");
        return page;
    }

    private static async Task<int> Made(string label)
    {
        var crate = ShownCrate.Labelled(label);
        await crate.Save(cancellationToken: Ct);
        return crate.Id;
    }

    private static Task Until(Rendered page, string label) =>
        Until(page, html => html.Contains(">" + label + "<", StringComparison.Ordinal));

    // Renders the page until its reads have landed, as a live session renders once a read does. Asked of the markup alone: a
    // component's field may be set right after the render, and the page would be handed over still saying "loading".
    private static async Task Until(Rendered page, Func<string, bool> shown)
    {
        var deadline = DateTimeOffset.UtcNow + Patience;
        while (true)
        {
            if (shown(page.Render()))
            {
                return;
            }

            Assert.True(DateTimeOffset.UtcNow < deadline, "The page never showed what it read: " + page.Html);
            await Task.Delay(20, Ct);
        }
    }

    // The fake keeps what it was handed; the action on a toast is read off it.
    private static ToastMessage LastToast(ToastFake toasts) =>
        ((List<ToastMessage>)typeof(ToastFake).GetField("_shown", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(toasts)!)[^1];

    /// <summary>A crate shown by a query, and buttons that relabel or delete it by the version-less entries.</summary>
    private sealed class CratePage(int id, string label, int? relabels = null, RowVersion? given = null) : Component
    {
        private Query<ShownCrate?> Crate => Query(() => ShownCrate.FindOrDefault(id));

        protected override Component? Render() =>
            Crate.State is Loading
                ? P["loading"]
                : Crate.Data is { } crate
                    ? Div[
                        P[crate.Label],
                        Button.OnClick(Relabel)["Relabel"],
                        Button.OnClick(() => ShownCrate.Delete(id))["Delete"]
                    ]
                    : P["gone"];

        private Task Relabel() =>
            given is { } version
                ? ShownCrate.Relabel(relabels ?? id, version, label)
                : ShownCrate.Relabel(relabels ?? id, label);
    }

    /// <summary>A form-like page that loads its crate by hand into a field of its own.</summary>
    private sealed class CrateEditor(int id) : Component
    {
        internal string Label { get; private set; } = "";

        protected override async Task OnMount() => Label = (await ShownCrate.Find(id)).Label;

        protected override Component? Render() => Div[P[Label], Button.OnClick(() => ShownCrate.Relabel(id, Label + "!"))["Save"]];
    }

    /// <summary>A page that loads its crate by hand and deletes the one it holds.</summary>
    private sealed class CrateHolder(int id) : Component
    {
        internal ShownCrate? Crate { get; private set; }

        protected override async Task OnMount() => Crate = await ShownCrate.Find(id);

        protected override Component? Render() =>
            Crate is { } crate
                ? Div[
                    P[crate.Label],
                    Button.OnClick(() => ShownCrate.Delete(crate))["Delete"],
                    Button.OnClick(() => ShownCrate.Delete(crate.Id, new RowVersion(1)))["Delete at 1"]
                ]
                : P["loading"];
    }
}

/// <summary>A crate's line, projected to a row of the page's own with the version it was read at.</summary>
public sealed record CrateLine(int Id, RowVersion Version, string Label);

/// <summary>
///     A crate shown through a projection carrying its version, and buttons that relabel and delete it by the version-less entries.
/// </summary>
/// <remarks>
///     Its query is described by hand as the generator describes an app's (the one aggregate it reads; QuerySiteGeneratorTests):
///     this assembly sees Rask.Core's internal Query overloads, so the generator here cannot tell which one a call binds to.
/// </remarks>
public sealed partial class ProjectedCratePage(int id, string label) : Component
{
    private static readonly QuerySite ReadsTheCrate = new([typeof(ShownCrate)], null);

    private Query<List<CrateLine>> Lines =>
        Query(ReadsTheCrate, async _ => await ShownCrate.Where(c => c.Id == id).Select(c => new CrateLine(c.Id, c.Version, c.Label)));

    protected override Component? Render() =>
        Lines.Data is { } lines
            ? Div[lines.Select(line => Div.Key(line.Id)[
                P[line.Label],
                Button.OnClick(() => ShownCrate.Relabel(line.Id, label))["Relabel"],
                Button.OnClick(() => ShownCrate.Delete(line.Id))["Delete"]
            ])]
            : P[Lines.Error is { } failed ? "failed: " + failed : "loading"];
}

/// <summary>What a press of <see cref="TwoCratesPage" /> does to the first crate, inside its transaction.</summary>
public enum InTransaction
{
    Delete,
    DeleteNested,
    DeleteCaught,
    Relabel,
    RelabelThenRefuse,
}

/// <summary>What the app refuses after it saved.</summary>
public sealed class NotToday : Conflict
{
    public override string Sentence => "Not today.";
}

/// <summary>
///     Two crates and presses that each write both in one <c>Db.Transaction</c> of the app's: the second is relabelled, its
///     row locked, before the first is deleted or relabelled by the version-less entries.
/// </summary>
public sealed partial class TwoCratesPage(int id, int other) : Component
{
    private static readonly QuerySite ReadsCrates = new([typeof(ShownCrate)], null);

    private volatile bool _open;
    private int _readsWhileOpen;

    /// <summary>How many times the page's rows were read while a press had its transaction open.</summary>
    public int ReadsWhileOpen => _readsWhileOpen;

    private Query<List<CrateLine>> Lines => Query(ReadsCrates, async _ =>
    {
        // A read inside the transaction, as part of it, waits for nothing; one beside it waits for the rows it locked.
        if (_open && AmbientTransaction.Current is null)
        {
            Interlocked.Increment(ref _readsWhileOpen);
            return [];
        }

        return await ShownCrate.Where(c => c.Id == id || c.Id == other).OrderBy(c => c.Id).Select(c => new CrateLine(c.Id, c.Version, c.Label));
    });

    protected override Component? Render() =>
        Div[
            (Lines.Data ?? []).Select(line => P.Key(line.Id)[line.Label]),
            Enum.GetValues<InTransaction>().Select(press => Button.Key(press).OnClick(() => Press(press))[press.ToString()])
        ];

    private Task Press(InTransaction press) =>
        Db.Transaction(
            async () =>
            {
                _open = true;
                try
                {
                    await ShownCrate.Relabel(other, "moved");
                    await OnTheFirst(press);
                }
                finally
                {
                    _open = false;
                }
            },
            manyAggregates: "the crate and the one beside it go together");

    private async Task OnTheFirst(InTransaction press)
    {
        switch (press)
        {
            case InTransaction.DeleteNested:
                await Db.Transaction(() => ShownCrate.Delete(id));
                break;
            case InTransaction.DeleteCaught:
                await Assert.ThrowsAnyAsync<Stale>(() => ShownCrate.Delete(id));
                break;
            case InTransaction.Delete:
                await ShownCrate.Delete(id);
                break;
            case InTransaction.RelabelThenRefuse:
                await ShownCrate.Relabel(id, "never");
                throw new NotToday();
            default:
                await ShownCrate.Relabel(id, "page");
                break;
        }
    }
}

[Collection(SqlServerCollection.Name)]
public sealed class SqliteShownVersionParityTests() : ShownVersionParityTests(ProviderLeg.Sqlite("shown-versions"));

[Collection(SqlServerCollection.Name)]
public sealed class SqlServerShownVersionParityTests() : ShownVersionParityTests(ProviderLeg.SqlServer("rask_e2e_shown_versions"));

[Collection(PostgresCollection.Name)]
public sealed class PostgresShownVersionParityTests() : ShownVersionParityTests(ProviderLeg.Postgres(ShownCrateDbContext.Schema));
