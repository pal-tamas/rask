using System.Reflection;
using Rask.Core;
using Rask.Core.Messaging;
using Rask.Testing;

#pragma warning disable RASK014 // the pages below are each a test's root, built with their crate's id

namespace Rask.Providers.E2E.Tests;

using static Rask.Markup;

/// <summary>
///     A page checks what it showed: an entry its event calls with no version is checked against the version the page
///     showed — two pages over one crate, the second save refused and its page reading the crate again — on every provider.
///     An id the page never showed, a version the call gave, and a write made on no page are as they always were.
/// </summary>
public abstract class ShownVersionParityTests(ProviderLeg leg) : ParityTests<StampedCrateDbContext>(leg)
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    private protected override StampedCrateDbContext Open() => Leg.Open<StampedCrateDbContext>(o => new StampedCrateDbContext(o));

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
            var label = (await StampedCrate.Find(id, Ct)).Label;
            await Until(second, "first");
            await second.Click("Relabel");
            return (refused, label, second.Html, (await StampedCrate.Find(id, Ct)).Label);
        });

        Assert.Equal(1, refusedOnce);
        Assert.Equal("first", stored);
        Assert.Contains(">first<", shownAfter, StringComparison.Ordinal);
        Assert.Equal("second", savedOnRetry);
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
            await Until(page, () => editor.Label == "A");
            await StampedCrate.Relabel(id, "elsewhere", Ct);

            await page.Click("Save");
            var kept = editor.Label;
            var toast = LastToast(toasts);
            await toast.Action!.Run.Invoke();
            await Until(page, () => editor.Label == "elsewhere");
            await page.Click("Save");
            return (kept, toast.Message, editor.Label, (await StampedCrate.Find(id, Ct)).Label);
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
            await StampedCrate.Relabel(other, "moved on", Ct);

            await page.Click("Relabel");

            return (await StampedCrate.Find(other, Ct)).Label;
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
            await StampedCrate.Relabel(id, "B", Ct);
            var page = Rendered.Render(new CratePage(id, "page", given: new RowVersion(1)));
            await Until(page, "B");

            await page.Click("Relabel");

            return (await StampedCrate.Find(id, Ct)).Label;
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
            var loaded = await StampedCrate.Find(id, Ct);
            await StampedCrate.Relabel(id, "meanwhile", Ct);
            loaded.Relabel("job");

            var stale = await Assert.ThrowsAsync<Stale>(() => loaded.Save(cancellationToken: Ct));

            return (stale, (await StampedCrate.Find(id, Ct)).Label);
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
            await StampedCrate.Relabel(id, "B", Ct);

            await StampedCrate.Relabel(id, "test", Ct);

            return (await StampedCrate.Find(id, Ct)).Label;
        });

        Assert.Equal("test", label);
    }

    private static async Task<int> Made(string label)
    {
        var crate = StampedCrate.Labelled(label);
        await crate.Save(cancellationToken: Ct);
        return crate.Id;
    }

    private static Task Until(Rendered page, string label) =>
        Until(page, () => page.Html.Contains(">" + label + "<", StringComparison.Ordinal));

    // Renders the page until its reads have landed, as a live session renders once a read does.
    private static async Task Until(Rendered page, Func<bool> shown)
    {
        var deadline = DateTimeOffset.UtcNow + Patience;
        while (true)
        {
            page.Render();
            if (shown())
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

    /// <summary>A crate shown by a query, and a button that relabels a crate by the version-less entry.</summary>
    private sealed class CratePage(int id, string label, int? relabels = null, RowVersion? given = null) : Component
    {
        private Query<StampedCrate> Crate => Query(() => StampedCrate.Find(id));

        protected override Component? Render() =>
            Crate.Data is { } crate
                ? Div[
                    P[crate.Label],
                    Button.OnClick(Relabel)["Relabel"]
                ]
                : P["loading"];

        private Task Relabel() =>
            given is { } version
                ? StampedCrate.Relabel(relabels ?? id, version, label)
                : StampedCrate.Relabel(relabels ?? id, label);
    }

    /// <summary>A form-like page that loads its crate by hand into a field of its own.</summary>
    private sealed class CrateEditor(int id) : Component
    {
        internal string Label { get; private set; } = "";

        protected override async Task OnMount() => Label = (await StampedCrate.Find(id)).Label;

        protected override Component? Render() => Button.OnClick(() => StampedCrate.Relabel(id, Label + "!"))["Save"];
    }
}

[Collection(SqlServerCollection.Name)]
public sealed class SqliteShownVersionParityTests() : ShownVersionParityTests(ProviderLeg.Sqlite("shown-versions"));

[Collection(SqlServerCollection.Name)]
public sealed class SqlServerShownVersionParityTests() : ShownVersionParityTests(ProviderLeg.SqlServer("rask_e2e_shown_versions"));

[Collection(PostgresCollection.Name)]
public sealed class PostgresShownVersionParityTests() : ShownVersionParityTests(ProviderLeg.Postgres(StampedCrateDbContext.Schema));
