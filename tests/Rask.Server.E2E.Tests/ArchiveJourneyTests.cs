using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using Rask.Core;
using Rask.Core.Routing;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

using Ui = Rask.Old.Ui;

/// <summary>
///     A list of archivable rows in a real browser on a live server page: a row's ⋯ archives it after asking, and it
///     leaves the list; the filters' "Archived" switch lists it alone, where its ⋯ offers the restore instead; restored,
///     it is back in the list, and a row the reader may not archive offers neither. One journey over one load.
/// </summary>
/// <remarks>
///     What the menu items say and that each asks first is the kit's own test's (<c>UiRowActionsTests</c>); the rule that
///     decides <see cref="IArchivableRow.MayArchive" /> and the refused writes of an archived row are Rask.Data's
///     (<c>ArchivingTests</c>).
/// </remarks>
public sealed class ArchiveJourneyTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private const string Panel = "dialog[data-ui-flyout]";
    private const string Yes = "#ui-confirm [data-rask-confirm-dialog=go]";
    private const string No = "#ui-confirm [data-rask-confirm-dialog=no]";

    private static string Menu(string plate) => $"#row-{plate} [data-ui-row-actions] [data-ui-tooltip] > button";

    private static string Item(string plate, string key) => $"#row-{plate} [role=menu] [data-rask-key={key}]";

    [Fact]
    public async Task A_reader_archives_a_row_finds_it_under_the_archived_filter_and_restores_it()
    {
        var rows = new ArchiveJourneyRows();
        await using var session = await HookSession.OpenAsync<ArchiveJourneyApp>(
            playwright,
            path: "/archive-journey",
            services: services => services.AddRaskEvents().AddSingleton(rows),
            journey: nameof(ArchiveJourneyTests));
        var page = session.Page;

        await session.StepAsync("a row's archive asks first, and a no leaves it in the list", async () =>
        {
            await Expect(page.Locator("tbody tr")).ToHaveCountAsync(3);
            await page.ClickAsync(Menu("ABC-123"));
            await Expect(page.Locator(Item("ABC-123", "restore"))).ToHaveCountAsync(0);
            await page.ClickAsync(Item("ABC-123", "archive"));
            await Expect(page.Locator("#ui-confirm")).ToBeVisibleAsync();

            await page.ClickAsync(No);

            await Expect(page.Locator("#ui-confirm")).ToBeHiddenAsync();
            await Expect(page.Locator("#row-ABC-123")).ToBeVisibleAsync();
            Assert.False(rows.Archived("ABC-123"));
        });

        await session.StepAsync("a yes archives it, and it leaves the list", async () =>
        {
            await page.ClickAsync(Menu("ABC-123"));
            await page.ClickAsync(Item("ABC-123", "archive"));
            await page.ClickAsync(Yes);

            await Expect(page.Locator("#row-ABC-123")).ToHaveCountAsync(0);
            await Expect(page.Locator("tbody tr")).ToHaveCountAsync(2);
            Assert.True(rows.Archived("ABC-123"));
        });

        await session.StepAsync("a row the reader may not archive offers neither the archive nor the restore", async () =>
        {
            await page.ClickAsync(Menu("LCK-001"));

            await Expect(page.Locator(Item("LCK-001", "edit"))).ToBeVisibleAsync();
            await Expect(page.Locator(Item("LCK-001", "archive"))).ToHaveCountAsync(0);
            await Expect(page.Locator(Item("LCK-001", "restore"))).ToHaveCountAsync(0);
            await page.Keyboard.PressAsync("Escape");
        });

        await session.StepAsync("the filters' Archived switch lists the archived row alone, kept in the address", async () =>
        {
            await page.ClickAsync("[data-ui-filters] [data-ui-modal-trigger] button");
            await page.Locator(Panel + " [data-ui-field]").Filter(new() { HasTextString = "Archived" }).Locator("[data-ui-switch]").ClickAsync();

            await Expect(page).ToHaveURLAsync(new Regex(@"archived=true"));
            await page.Locator(Panel + " button").Filter(new() { HasTextString = "Close" }).ClickAsync();
            await Expect(page.Locator("tbody tr")).ToHaveCountAsync(1);
            await Expect(page.Locator("#row-ABC-123")).ToBeVisibleAsync();
        });

        await session.StepAsync("its menu offers the restore, which asks first and brings it back to the list", async () =>
        {
            await page.ClickAsync(Menu("ABC-123"));
            await Expect(page.Locator(Item("ABC-123", "archive"))).ToHaveCountAsync(0);
            await page.ClickAsync(Item("ABC-123", "restore"));
            await page.ClickAsync(Yes);

            await Expect(page.Locator("#row-ABC-123")).ToHaveCountAsync(0);
            Assert.False(rows.Archived("ABC-123"));
            await page.GotoAsync(session.BaseUrl + "/archive-journey");
            await Expect(page.Locator("tbody tr")).ToHaveCountAsync(3);
            await Expect(page.Locator("#row-ABC-123")).ToBeVisibleAsync();
            Assert.Empty(session.PageErrors);
        });
    }
}

/// <summary>The app: its router, the kit's sheet and its confirm.</summary>
public sealed partial class ArchiveJourneyApp : Component
{
    protected override Component? HeadAssets => [Markup.Title["archive journey"], Markup.Style[Raw.Value(UiStylesheet.Css)]];

    protected override string? HtmlLang => "en";

    protected override Component? Render() => Div[Router, Ui.Confirm];
}

/// <summary>A trailers list as an app writes it: an "Archived" filter in its address and a ⋯ on each row.</summary>
[Route("/archive-journey")]
public sealed partial class ArchiveJourneyPage : Component
{
    private readonly ArchiveJourneyRows _rows;

    public ArchiveJourneyPage(ArchiveJourneyRows rows, IEvents dispatcher)
    {
        _rows = rows;
        rows.Announce(() => dispatcher.Publish(new TrailersChanged()));
    }

    [QueryParam] public bool Archived { get; set; }

    // The list, read for the filter in the address and again when an archive or a restore is announced.
    private Query<List<ArchiveJourneyRows.Trailer>> Trailers => Query(() => _rows.Listed(Archived)).On<TrailersChanged>();

    protected override Component? Render()
    {
        var filters = Ui.Filters[Ui.Switch.ShowsArchived(() => Archived)];

        return Main.Class("p-6 space-y-4")[
            filters,
            Ui.Table.Class("w-full")[
                Ui.TableColumns[Ui.TableColumn["Plate"], Ui.TableColumn.End[Span.Class("sr-only")["Actions"]]],
                Ui.TableRows[(Trailers.Data ?? []).Select(row => Ui.TableRow.Key(row.Plate).Id($"row-{row.Plate}")[
                    Ui.TableCell[row.Plate],
                    Ui.TableCell.End[Ui.RowActions.Key(row.Plate).OnEdit(() => { }).Row(row)]
                ])]
            ]
        ];
    }
}

/// <summary>An archive or a restore of a trailer: what the list reads again on.</summary>
public sealed record TrailersChanged : IEvent;

/// <summary>The trailers, kept for the whole journey: two the reader may archive and one they may not.</summary>
public sealed class ArchiveJourneyRows
{
    private readonly List<Trailer> _rows;
    private Func<Task> _announce = static () => Task.CompletedTask;

    public ArchiveJourneyRows() =>
        _rows = [new("ABC-123", mayArchive: true, Changed), new("XYZ-789", mayArchive: true, Changed), new("LCK-001", mayArchive: false, Changed)];

    /// <summary>The rows in use, or the archived ones alone.</summary>
    public List<Trailer> Listed(bool archived)
    {
        lock (_rows)
        {
            return [.. _rows.Where(row => row.IsArchived == archived)];
        }
    }

    /// <summary>What the page says to announce a change by.</summary>
    /// <param name="announce">Publishes <see cref="TrailersChanged" />.</param>
    public void Announce(Func<Task> announce) => _announce = announce;

    private Task Changed() => _announce();

    /// <summary>Whether the row of <paramref name="plate" /> is archived now.</summary>
    public bool Archived(string plate)
    {
        lock (_rows)
        {
            return _rows.Single(row => row.Plate == plate).IsArchived;
        }
    }

    /// <summary>A trailer's read face as the generated one answers the menu: its rule, its state, its two entries.</summary>
    public sealed class Trailer(string plate, bool mayArchive, Func<Task> changed) : IArchivableRow
    {
        private volatile bool _archived;

        public string Plate { get; } = plate;

        public bool MayArchive { get; } = mayArchive;

        public bool IsArchived => _archived;

        public Task Archive()
        {
            _archived = true;
            return changed();
        }

        public Task Restore()
        {
            _archived = false;
            return changed();
        }
    }
}
