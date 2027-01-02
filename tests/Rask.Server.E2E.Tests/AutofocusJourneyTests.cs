using Microsoft.Playwright;
using Rask.Core;
using Rask.Core.Live;
using Rask.Core.Routing;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test app; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

using Ui = Rask.Old.Ui;

/// <summary>
///     A field that carries <c>autofocus</c> has focus when its page is reached in place, as it has when the
///     same address is loaded — and when it arrives on the page the reader is already on.
/// </summary>
/// <remarks>
///     <para>
///         A browser acts on <c>autofocus</c> when it loads a document; a navigation in an open session is a morph
///         of the document that is already there, so the runtime acts on it (<c>rask-autofocus.ts</c>). The route is
///         announced either way, a page without the attribute is focused where it always was, and a reader who is
///         typing is never interrupted.
///     </para>
///     <para>
///         Two journeys: the desk walked with diffs (every way of reaching the form, a page without the attribute,
///         fields arriving in rows, a section and modals, and the platform's own Back between two plain documents),
///         and the form arriving as a whole page on a host that sends every render whole.
///     </para>
/// </remarks>
public sealed class AutofocusJourneyTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    [Fact]
    public async Task Every_way_of_reaching_a_form_or_a_field_arriving_on_the_page_focuses_its_autofocus_field()
    {
        SocketFrames? watched = null;
        await using var session = await HookSession.OpenAsync<AutofocusJourneyApp>(
            playwright,
            path: "/desk/new",
            beforeLoad: opened =>
            {
                watched = SocketFrames.Of(opened);
                return Task.CompletedTask;
            },
            journey: nameof(AutofocusJourneyTests));
        var page = session.Page;
        var frames = watched!;
        await ReadyAsync(page, frames, "New entry");

        await session.StepAsync("the address of a form loaded whole focuses its autofocus field", async () =>
        {
            var focus = await session.FocusAsync();

            Assert.Equal("name", focus);
        });

        await session.StepAsync("back to a form focuses its autofocus field as a browser going back to a document does", async () =>
        {
            await page.ClickAsync("#to-list");
            await Expect(page.Locator("#heading")).ToHaveTextAsync("Entries");

            await page.GoBackAsync();
            await Expect(page.Locator("#heading")).ToHaveTextAsync("New entry");

            await Expect(page.Locator("#name")).ToBeFocusedAsync();
        });

        await session.StepAsync("a link to a form focuses its autofocus field, announces the page and typing goes into the field", async () =>
        {
            await LoadAsync(session, frames, "/desk/list", "Entries");

            await page.ClickAsync("#to-new");
            await Expect(page.Locator("#heading")).ToHaveTextAsync("New entry");
            await page.WaitForFunctionAsync("() => document.querySelector('.rask-route-announcer').textContent === 'New entry | Desk'");
            var focus = await session.FocusAsync();
            await page.Keyboard.TypeAsync("Ada");

            Assert.Equal("name", focus);
            await Expect(page.Locator("#name")).ToHaveValueAsync("Ada");
            Assert.False(await page.EvaluateAsync<bool>("() => document.getElementById('main').hasAttribute('tabindex')"), "the page's content was made focusable for a focus it never got");
            Assert.True(frames.FullPages.Count == 0, frames.Trace());
            Assert.Single(frames.Morphs);
        });

        await session.StepAsync("a handler that goes to a form focuses its autofocus field", async () =>
        {
            await LoadAsync(session, frames, "/desk/list", "Entries");

            await page.ClickAsync("#go-new");
            await Expect(page.Locator("#heading")).ToHaveTextAsync("New entry");

            await Expect(page.Locator("#name")).ToBeFocusedAsync();
        });

        await session.StepAsync("a page that sends the reader on to a form focuses the form's autofocus field", async () =>
        {
            await LoadAsync(session, frames, "/desk/list", "Entries");

            await page.ClickAsync("#to-guarded");
            await Expect(page.Locator("#heading")).ToHaveTextAsync("New entry");

            await Expect(page.Locator("#name")).ToBeFocusedAsync();
            await Expect(page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/desk/new$"));
        });

        await session.StepAsync("a field the navigation kept and only marked autofocus is focused too", async () =>
        {
            await LoadAsync(session, frames, "/desk/twin-a", "Twin A");
            await page.EvaluateAsync("() => { window.__twin = document.getElementById('twin'); }");

            await page.ClickAsync("#to-twin-b");
            await Expect(page.Locator("#heading")).ToHaveTextAsync("Twin B");

            await Expect(page.Locator("#twin")).ToBeFocusedAsync();
            Assert.True(await page.EvaluateAsync<bool>("() => window.__twin === document.getElementById('twin')"), "the field is not the node it was");
            Assert.True(frames.FullPages.Count == 0, frames.Trace());
            Assert.Empty(frames.Morphs);
        });

        await session.StepAsync("a page with no autofocus field is focused on its content and announced as before", async () =>
        {
            await LoadAsync(session, frames, "/desk/list", "Entries");

            await page.ClickAsync("#to-plain");
            await Expect(page.Locator("#heading")).ToHaveTextAsync("Plain");
            await page.WaitForFunctionAsync("() => document.querySelector('.rask-route-announcer').textContent === 'Plain | Desk'");

            Assert.Equal("main", await session.FocusAsync());
        });

        await session.StepAsync("a row that arrives with an autofocus field is focused once and not again by a later render", async () =>
        {
            await LoadAsync(session, frames, "/desk/list", "Entries");

            await page.ClickAsync("#add-row");
            await Expect(page.Locator("#row-1")).ToBeFocusedAsync();
            await page.ClickAsync("#bump");
            await Expect(page.Locator("#bumped")).ToHaveTextAsync("bumped=1");

            Assert.Equal("bump", await session.FocusAsync());
            await Expect(page.Locator("#row-1")).ToHaveAttributeAsync("autofocus", string.Empty);
        });

        await session.StepAsync("a row that arrives while the reader types in another field leaves the reader there", async () =>
        {
            await LoadAsync(session, frames, "/desk/list", "Entries");

            await page.ClickAsync("#add-row-slowly");
            await page.ClickAsync("#search");
            await page.Keyboard.TypeAsync("glo");
            await Expect(page.Locator("#row-1")).ToBeVisibleAsync();
            await page.Keyboard.TypeAsync("ck");

            Assert.Equal("search", await session.FocusAsync());
            await Expect(page.Locator("#search")).ToHaveValueAsync("glock");
            await Expect(page.Locator("#row-1")).ToHaveValueAsync(string.Empty);
        });

        await session.StepAsync("a section that appears with an autofocus field is focused", async () =>
        {
            await LoadAsync(session, frames, "/desk/list", "Entries");

            await page.ClickAsync("#show-section");

            await Expect(page.Locator("#section-field")).ToBeFocusedAsync();
        });

        await session.StepAsync("a modal the page opens is focused by the browser alone, and a field arriving in it is focused", async () =>
        {
            await LoadAsync(session, frames, "/desk/list", "Entries");

            await page.ClickAsync("#open-modal");
            await Expect(page.Locator("#modal-first")).ToBeVisibleAsync();
            var opened = await page.EvaluateAsync<string>("() => document.activeElement.hasAttribute('data-ui-focus-placeholder') ? 'placeholder' : document.activeElement.id || document.activeElement.tagName");
            await page.ClickAsync("#modal-more");

            Assert.Equal("placeholder", opened);
            await Expect(page.Locator("#modal-extra")).ToBeFocusedAsync();
        });

        await session.StepAsync("a modal that opens in the frame that brings its form focuses the form's autofocus field", async () =>
        {
            await LoadAsync(session, frames, "/desk/list", "Entries");

            await page.ClickAsync("#open-fresh-modal");

            await Expect(page.Locator("#fresh-field")).ToBeFocusedAsync();
        });

        await session.StepAsync("a browser going back to a document focuses its autofocus field", async () =>
        {
            // The platform's own answer, which the runtime's Back follows: two documents no runtime is on, in a tab
            // of the journey's own.
            var probe = await page.Context.NewPageAsync();
            await probe.RouteAsync("http://probe.test/**", route => route.FulfillAsync(new RouteFulfillOptions
            {
                ContentType = "text/html",
                Body = route.Request.Url.EndsWith("/form", StringComparison.Ordinal)
                    ? "<!doctype html><title>form</title><a id=away href=/away>away</a><input id=first><input id=name autofocus>"
                    : "<!doctype html><title>away</title><p id=away-page>away</p>",
            }));
            await probe.GotoAsync("http://probe.test/form");
            // The browser gives the focus after the load, in a task of its own: waited for, then read.
            await Expect(probe.Locator("#name")).ToBeFocusedAsync();
            var loaded = await probe.EvaluateAsync<string>("() => document.activeElement.id");
            await probe.ClickAsync("#away");
            await Expect(probe.Locator("#away-page")).ToBeVisibleAsync();

            await probe.GoBackAsync();
            await Expect(probe.Locator("#name")).ToBeVisibleAsync();

            Assert.Equal("name", loaded);
            await Expect(probe.Locator("#name")).ToBeFocusedAsync();
            await probe.CloseAsync();
        });
    }

    [Fact]
    public async Task A_form_that_arrives_as_a_whole_page_focuses_its_autofocus_field()
    {
        SocketFrames? watched = null;
        await using var session = await HookSession.OpenAsync<AutofocusJourneyApp>(
            playwright,
            path: "/desk/list",
            live: o => o.DiffMode = LiveDiffMode.DisabledFull,
            beforeLoad: opened =>
            {
                watched = SocketFrames.Of(opened);
                return Task.CompletedTask;
            },
            journey: nameof(AutofocusJourneyTests) + "-whole-page");
        var page = session.Page;
        var frames = watched!;
        await ReadyAsync(page, frames, "Entries");

        await session.StepAsync("a link to the form, answered with the whole page, focuses its autofocus field", async () =>
        {
            await page.ClickAsync("#to-new");
            await Expect(page.Locator("#heading")).ToHaveTextAsync("New entry");

            await Expect(page.Locator("#name")).ToBeFocusedAsync();
            Assert.True(frames.FullPages.Count > 0, frames.Trace());
        });
    }

    // A step that starts from a page as it loads: every row, section and modal of the one before is gone.
    private static async Task LoadAsync(HookSession session, SocketFrames frames, string path, string heading)
    {
        await session.Page.GotoAsync(session.BaseUrl + path);
        await ReadyAsync(session.Page, frames, heading);
    }

    // The page's heading is there and the route announcer with it; what the load carried is forgotten.
    private static async Task ReadyAsync(IPage page, SocketFrames frames, string heading)
    {
        await Expect(page.Locator("#heading")).ToHaveTextAsync(heading);
        await page.WaitForFunctionAsync("() => document.querySelector('.rask-route-announcer') !== null");
        frames.Clear();
    }
}

/// <summary>A desk: a layout with a field of its own, and pages with and without an <c>autofocus</c> field.</summary>
public sealed partial class AutofocusJourneyApp : Component
{
    protected override Component? HeadAssets => Markup.Title["Desk"];

    protected override string? HtmlLang => "en";

    protected override Component? Render() => Router;
}

[Route("/desk")]
public sealed partial class DeskLayout(RouteState route) : Component
{
    protected override Component? HeadAssets => Title[route.Title is { } title ? title + " | Desk" : "Desk"];

    protected override Component? Render() =>
        Div.Id("layout")[
            Header[Input.Value(string.Empty).Id("search")],
            Main.Id("main")[Outlet]
        ];
}

[Route("list")]
[ParentRoute(typeof(DeskLayout))]
public sealed partial class DeskListPage : Component
{
    private int _rows;
    private int _bumped;
    private bool _section;
    private bool _modal;
    private bool _more;
    private bool _fresh;

    protected override string? PageTitle => "Entries";

    protected override Component? Render() =>
    [
        H1.Id("heading")["Entries"],
        Nav[
            NavLink.Href(Routes.DeskNewPage()).Id("to-new")["New entry"],
            NavLink.Href(Routes.DeskGuardedPage()).Id("to-guarded")["Guarded"],
            NavLink.Href(Routes.DeskPlainPage()).Id("to-plain")["Plain"]
        ],
        Button.Id("go-new").OnClick(() => Routes.DeskNewPage().Go())["go"],
        Button.Id("add-row").OnClick(() => _rows++)["add"],
        Button.Id("add-row-slowly").OnClick(AddSlowly)["add slowly"],
        Button.Id("bump").OnClick(() => _bumped++)["bump"],
        Span.Id("bumped")[$"bumped={_bumped}"],
        Button.Id("show-section").OnClick(() => _section = true)["show"],
        Button.Id("open-modal").OnClick(() => _modal = true)["open"],
        Button.Id("open-fresh-modal").OnClick(() => _fresh = true)["open fresh"],
        Table[
            Tbody[
                Enumerable.Range(1, _rows).Select(n => (Component)Tr.Key(n)[Td[Input.Value(string.Empty).Id($"row-{n}").Autofocus(true)]]).ToArray()
            ]
        ],
        Div.Id("section-slot")[_section ? Section[Input.Value(string.Empty).Id("section-field").Autofocus(true)] : null],
        Ui.Dialog.Open(_modal).OnClose(() => _modal = false)[
            Input.Value(string.Empty).Id("modal-first").Autofocus(true),
            Button.Id("modal-more").OnClick(() => _more = true)["more"],
            Div.Id("modal-slot")[_more ? Input.Value(string.Empty).Id("modal-extra").Autofocus(true) : null]
        ],
        // An editor dialog the address opens: its form is drawn in the frame that opens it, never before.
        Ui.Dialog.Open(_fresh).OnClose(() => _fresh = false)[
            _fresh ? Input.Value(string.Empty).Id("fresh-field").Autofocus(true) : null
        ],
    ];

    private async Task AddSlowly()
    {
        await Task.Delay(TimeSpan.FromMilliseconds(600));
        _rows++;
    }
}

[Route("new")]
[ParentRoute(typeof(DeskLayout))]
public sealed partial class DeskNewPage : Component
{
    protected override string? PageTitle => "New entry";

    protected override Component? Render() =>
    [
        H1.Id("heading")["New entry"],
        NavLink.Href(Routes.DeskListPage()).Id("to-list")["Entries"],
        Fieldset[
            Input.Value(string.Empty).Id("code"),
            Input.Value(string.Empty).Id("name").Autofocus(true)
        ],
    ];
}

[Route("plain")]
[ParentRoute(typeof(DeskLayout))]
public sealed partial class DeskPlainPage : Component
{
    protected override string? PageTitle => "Plain";

    protected override Component? Render() => [H1.Id("heading")["Plain"], P["Nothing here asks for focus."]];
}

// Always sends the reader on to the form.
[Route("guarded")]
[ParentRoute(typeof(DeskLayout))]
public sealed partial class DeskGuardedPage : Component
{
    protected override string? PageTitle => "Guarded";

    protected override Task OnMount()
    {
        Routes.DeskNewPage().Go();
        return Task.CompletedTask;
    }

    protected override Component? Render() => H1.Id("heading")["Guarded"];
}

// Two pages of one shape: going from one to the other changes words and attributes, and no node.
[Route("twin-a")]
[ParentRoute(typeof(DeskLayout))]
public sealed partial class DeskTwinAPage : Component
{
    protected override string? PageTitle => "Twin A";

    protected override Component? Render() =>
        Div[H1.Id("heading")["Twin A"], NavLink.Href(Routes.DeskTwinBPage()).Id("to-twin-b")["other"], Input.Value(string.Empty).Id("twin")];
}

[Route("twin-b")]
[ParentRoute(typeof(DeskLayout))]
public sealed partial class DeskTwinBPage : Component
{
    protected override string? PageTitle => "Twin B";

    protected override Component? Render() =>
        Div[H1.Id("heading")["Twin B"], NavLink.Href(Routes.DeskTwinAPage()).Id("to-twin-b")["other"], Input.Value(string.Empty).Id("twin").Autofocus(true)];
}
