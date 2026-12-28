using System.Globalization;
using System.Text.RegularExpressions;
using Rask.Core.Querying;
using Rask.Values;
using Rask.Wire;

#pragma warning disable RASK014 // the page is the test's root, built with what it shows

namespace Rask.Core.Tests.Live;

using static Rask.Markup;

/// <summary>
///     What a yes to a <c>.Confirm(…)</c> is judged by when its page read its rows again under the question: what the page
///     showed as it asked. A list that read a colleague's save while the dialog was open has not made it seen.
/// </summary>
/// <remarks>Which handler the yes runs is <see cref="AskedPressTests" />'; an entry's delete over a database <c>ConfirmOnAChangingListTests</c>'.</remarks>
public sealed class AskedPageTests
{
    [Fact]
    public async Task A_yes_is_judged_by_the_rows_the_page_showed_as_it_asked()
    {
        var page = new Shelf(new Crate(2, new RowVersion(3), "tea"));
        var browser = new Browser(page);

        await browser.Asks();
        await page.Reads(new Crate(2, new RowVersion(5), "coffee"));
        browser.Draws();
        await browser.SaysYes();

        Assert.Equal((new RowVersion(3), new RowVersion(3), false), page.Judged);
    }

    [Fact]
    public async Task A_yes_over_rows_read_again_with_nothing_shown_changed_still_shows_what_is_stored()
    {
        var page = new Shelf(new Crate(2, new RowVersion(3), "tea"));
        var browser = new Browser(page);

        await browser.Asks();
        await page.Reads(new Crate(2, new RowVersion(5), "tea"));
        browser.Draws();
        await browser.SaysYes();

        Assert.Equal((new RowVersion(3), new RowVersion(3), true), page.Judged);
    }

    // The question is told to the host with the page drawn under it, some milliseconds after it was asked.
    [Fact]
    public async Task A_question_told_after_the_rows_came_is_about_the_rows_before_them()
    {
        var page = new Shelf(new Crate(2, new RowVersion(3), "tea"));
        var browser = new Browser(page);

        await page.Reads(new Crate(2, new RowVersion(5), "coffee"));
        browser.Draws();
        await browser.Asks(ago: 60_000);
        await browser.SaysYes();

        Assert.Equal(new RowVersion(3), page.Judged.Shown);
    }

    [Fact]
    public async Task A_press_that_answers_no_question_is_judged_by_the_page_as_it_is()
    {
        var page = new Shelf(new Crate(2, new RowVersion(3), "tea"));
        var browser = new Browser(page);

        await browser.Asks();
        await page.Reads(new Crate(2, new RowVersion(5), "coffee"));
        browser.Draws();
        await browser.Presses();

        Assert.Equal((new RowVersion(5), new RowVersion(5), true), page.Judged);
    }

    [Fact]
    public async Task What_the_page_loaded_by_hand_is_what_it_had_loaded_as_it_asked()
    {
        var page = new Shelf(null) { ByHand = new Crate(2, new RowVersion(3), "tea") };
        var browser = new Browser(page);

        await browser.Asks();
        page.ByHand = new Crate(2, new RowVersion(5), "coffee");
        await browser.Loads();
        await browser.SaysYes();

        Assert.Equal((new RowVersion(3), new RowVersion(3), false), page.Judged);
    }

    [Fact]
    public async Task What_a_querys_lambda_loaded_is_what_it_had_loaded_as_the_page_asked()
    {
        var page = new Shelf(null) { InALambda = new Crate(2, new RowVersion(3), "tea") };
        var browser = new Browser(page);

        await browser.Asks();
        await browser.SaysYes();

        Assert.Equal((new RowVersion(3), new RowVersion(3)), (page.Judged.Shown, page.Judged.ToDelete));
    }

    [Fact]
    public async Task A_query_the_page_declared_under_the_question_shows_what_it_draws()
    {
        var page = new Shelf(null);
        page.LoadsByHandAs = 9;
        page.ByHand = new Crate(9, new RowVersion(1), "other");
        var browser = new Browser(page);

        await browser.Asks();
        await page.Reads(new Crate(2, new RowVersion(5), "coffee"));
        page.StateHasChanged();
        browser.Draws();
        await browser.SaysYes();

        Assert.Equal(new RowVersion(5), page.Judged.Shown);
    }

    private sealed record Crate(int Id, RowVersion Version, string Label);

    /// <summary>A page that shows crate 2 in one of three ways, and whose press asks what an entry's delete asks.</summary>
    private sealed partial class Shelf(Crate? row) : Component
    {
        private static readonly QuerySite ReadsCrates = new([typeof(Crate)], null);

        private Crate? _row = row;

        internal Crate? ByHand { get; set; }

        internal int LoadsByHandAs { get; set; } = 2;

        internal Crate? InALambda { get; init; }

        internal (RowVersion? Shown, RowVersion? ToDelete, bool StillShows) Judged { get; private set; }

        private Query<List<Crate>> Rows => Query(ReadsCrates, _ => Task.FromResult<List<Crate>>([_row!]));

        private Query<string> Loaded => Query(ReadsCrates, _ =>
        {
            PageVersions.Page!.Loaded(typeof(Crate), 2, InALambda!.Version, InALambda);
            return Task.FromResult(InALambda.Label);
        });

        internal Task Reads(Crate crate)
        {
            _row = crate;
            return Rows.Reload();
        }

        protected override Task OnMount()
        {
            Load();
            return Task.CompletedTask;
        }

        protected override Component? Render() => Div[
            _row is null ? null : P[Rows.Data?[0].Label],
            InALambda is null ? null : P[Loaded.Data],
            Button.OnClick(Judge)["Delete"],
            Button.OnClick(Load)["Load"]
        ];

        private void Load()
        {
            if (ByHand is { } crate)
            {
                PageVersions.Page!.Loaded(typeof(Crate), LoadsByHandAs, crate.Version, crate);
            }
        }

        private async Task Judge()
        {
            var shown = PageVersions.Page!.Shown(typeof(Crate), null, 2);
            var toDelete = PageVersions.Page!.ShownToDelete(typeof(Crate), null, 2, null);
            var stored = _row ?? new Crate(2, new RowVersion(5), "coffee");
            Judged = (shown, toDelete?.Version, toDelete is not null && await toDelete.StillShows(stored, stored.Version));
        }
    }

    /// <summary>The page's browser: what it was sent last, and what it sends back.</summary>
    private sealed class Browser
    {
        private readonly Component _page;
        private readonly Rendered _rendered;
        private string _id = "";
        private int _version;

        internal Browser(Component page)
        {
            _page = page;
            _rendered = Rendered.Render(page);
            _rendered.Render();
            Draws();
        }

        internal void Draws()
        {
            _rendered.Render();
            _id = Regex.Match(_rendered.Html, "data-rask-on-click=\"([^\"]+)\"", RegexOptions.None, TimeSpan.FromSeconds(1)).Groups[1].Value;
            _version = _page.HandlerVersionToSend(whole: true)!.Value;
            _page.HandlersSent();
        }

        internal Task Asks(int ago = 0) => Send($"\"type\":\"asks\",\"asks\":1,\"ago\":{ago.ToString(CultureInfo.InvariantCulture)}");

        internal Task SaysYes() => Send("\"type\":\"click\",\"asked\":1");

        internal async Task Loads() => await _rendered.Click("Load");

        internal Task Presses() => Send("\"type\":\"click\"");

        private Task Send(string what) =>
            _rendered.TryInvoke(_id, $"{{{what},\"v\":{_version.ToString(CultureInfo.InvariantCulture)}}}");
    }
}
