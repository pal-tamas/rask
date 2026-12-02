using System.Text;
using Microsoft.Playwright;
using Rask.Core;
using Rask.Core.Routing;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK014 // the opaque host is a test-defined component with no generated entry
#pragma warning disable RASK019 // a small test app; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>
///     A child that changes element — and the page in the outlet above all — is answered with a morph of the
///     parent it is in, in a real browser: nothing outside that parent is touched, and inside it the morph
///     keeps what a whole-page morph keeps.
/// </summary>
/// <remarks>
///     <para>
///         The layout is what a navigation used to send again: a menu that scrolls, with a group the reader
///         opened; a header with a field the server does not bind, holding what the reader typed; a breadcrumb
///         whose item is words on one page and a link on the other. None of that is the render's to know, so a
///         whole page morphed over it put the group and the field back as they were served.
///     </para>
///     <para>
///         <see cref="MorphGuardsPage" /> holds everything a morph must step around in ONE parent, beside a
///         child that changes element: what a script drew, a node a script added, a modal dialog
///         and a popover the reader opened, a checkbox whose state is the reader's, an inline script, a drawing.
///     </para>
///     <para>
///         One journey: the layout's pages (a navigation, Back and Forward, the buttons that came with a page,
///         typing beside a morph), then <see cref="MorphGuardsPage" /> (a drawing reshaped, everything a morph steps
///         around).
///     </para>
/// </remarks>
public sealed class SubtreeMorphJourneyTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private const string SvgNamespace = "http://www.w3.org/2000/svg";

    [Fact]
    public async Task Moving_between_the_layouts_pages_and_morphing_inside_one_leaves_alone_everything_the_render_does_not_change()
    {
        SocketFrames? watched = null;
        await using var session = await HookSession.OpenAsync<MorphJourneyApp>(
            playwright,
            path: "/shop/orders",
            beforeLoad: opened =>
            {
                watched = SocketFrames.Of(opened);
                return Task.CompletedTask;
            },
            journey: nameof(SubtreeMorphJourneyTests));
        var page = session.Page;
        var frames = watched!;
        await ReadyAsync(page, frames, "Orders");

        await session.StepAsync("going to another page of the layout keeps what was typed in the header, the menu's scroll and its open group", async () =>
        {
            await page.ClickAsync("#group-summary");
            await page.EvaluateAsync("() => { document.getElementById('menu').scrollTop = 300; window.__search = document.getElementById('search'); }");
            await page.ClickAsync("#search");
            await page.Keyboard.TypeAsync("glock");

            await page.EvaluateAsync("() => document.getElementById('to-new').click()");
            await Expect(page.Locator("#heading")).ToHaveTextAsync("New order");

            // Focus is not asserted: a navigation that arrives moves it to the page's content on purpose, for a
            // reader who cannot see that the page changed (focusAndAnnounceRoute), whatever the reply was.
            await Expect(page).ToHaveTitleAsync("New order | Shop");
            await Expect(page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/shop/orders/new$"));
            await Expect(page.Locator("#search")).ToHaveValueAsync("glock");
            await Expect(page.Locator("#crumb-list a")).ToHaveTextAsync("Orders");
            Assert.True(await page.EvaluateAsync<bool>("() => window.__search === document.getElementById('search')"), "the header's field is not the node it was");
            Assert.Equal(300, await page.EvaluateAsync<int>("() => document.getElementById('menu').scrollTop"));
            Assert.True(await page.EvaluateAsync<bool>("() => document.getElementById('group').open"), "the group the reader opened was closed");
            Assert.True(frames.FullPages.Count == 0, frames.Trace());
            Assert.Equal(2, frames.Morphs.Count);
            Assert.True(frames.LargestReply < 3_000, frames.Trace());
            Assert.Empty(session.PageErrors);
        });

        await session.StepAsync("back and forward bring each page and its title again and still leave the header and the menu alone", async () =>
        {
            // From where the step before left the reader: on the form, the group open, "glock" in the header.
            frames.Clear();

            await page.GoBackAsync();
            await Expect(page.Locator("#heading")).ToHaveTextAsync("Orders");
            var titleBack = await page.TitleAsync();
            var crumbBack = await page.Locator("#crumb-list").InnerHTMLAsync();
            await page.GoForwardAsync();
            await Expect(page.Locator("#heading")).ToHaveTextAsync("New order");

            await Expect(page).ToHaveTitleAsync("New order | Shop");
            await Expect(page.Locator("#search")).ToHaveValueAsync("glock");
            await Expect(page.Locator("#name")).ToHaveValueAsync(string.Empty);
            Assert.Equal("Orders | Shop", titleBack);
            Assert.StartsWith("<div>Orders</div>", crumbBack, StringComparison.Ordinal);
            Assert.True(await page.EvaluateAsync<bool>("() => document.getElementById('group').open"), "the group the reader opened was closed");
            Assert.True(frames.FullPages.Count == 0, frames.Trace());
            Assert.Empty(session.PageErrors);
        });

        await session.StepAsync("a button that arrived with the page runs its own handler, and the one after the outlet still runs its own", async () =>
        {
            await page.ClickAsync("#crumb-list a");
            await Expect(page.Locator("#heading")).ToHaveTextAsync("Orders");
            frames.Clear();

            await page.ClickAsync("#to-new");
            await Expect(page.Locator("#heading")).ToHaveTextAsync("New order");
            await page.ClickAsync("#save");
            await page.ClickAsync("#after-outlet");
            await page.ClickAsync("#save");

            await Expect(page.Locator("#saved")).ToHaveTextAsync("saved=2");
            await Expect(page.Locator("#after-count")).ToHaveTextAsync("after=1");
            Assert.True(frames.FullPages.Count == 0, frames.Trace());
            Assert.Empty(session.PageErrors);
        });

        await session.StepAsync("one element in place of another beside the field being typed in leaves its focus, caret and text", async () =>
        {
            // The form the step before arrived at: its status still "free", its field empty.
            frames.Clear();
            await page.EvaluateAsync("() => { window.__name = document.getElementById('name'); }");

            await page.ClickAsync("#check-slowly");
            await page.ClickAsync("#name");
            await page.Keyboard.TypeAsync("Range one");
            await page.Keyboard.PressAsync("ArrowLeft");
            await page.Keyboard.PressAsync("ArrowLeft");
            await page.Keyboard.PressAsync("ArrowLeft");
            await Expect(page.Locator("#status")).ToHaveTextAsync("taken");
            var caret = await page.EvaluateAsync<int>("() => document.getElementById('name').selectionStart");
            await page.Keyboard.TypeAsync("number ");

            await Expect(page.Locator("#name")).ToHaveValueAsync("Range number one");
            Assert.Equal("EM", await page.Locator("#status").EvaluateAsync<string>("status => status.tagName"));
            Assert.Equal("name", await session.FocusAsync());
            Assert.Equal(6, caret);
            Assert.True(await page.EvaluateAsync<bool>("() => window.__name === document.getElementById('name')"), "the field is not the node it was");
            Assert.True(frames.FullPages.Count == 0, frames.Trace());
            Assert.Single(frames.Morphs);
            Assert.Empty(session.PageErrors);
        });

        await session.StepAsync("a morph elsewhere on the page leaves the field being typed in with its focus, its caret and its text", async () =>
        {
            // The status has changed already: the form is loaded again, its status "free" and the header's field empty.
            await page.GotoAsync(session.BaseUrl + "/shop/orders/new");
            await ReadyAsync(page, frames, "New order");
            await page.EvaluateAsync("() => { window.__search = document.getElementById('search'); }");

            await page.ClickAsync("#check-slowly");
            await page.ClickAsync("#search");
            await page.Keyboard.TypeAsync("Range one");
            await page.Keyboard.PressAsync("ArrowLeft");
            await page.Keyboard.PressAsync("ArrowLeft");
            await page.Keyboard.PressAsync("ArrowLeft");
            await Expect(page.Locator("#status")).ToHaveTextAsync("taken");
            var caret = await page.EvaluateAsync<int>("() => document.getElementById('search').selectionStart");
            await page.Keyboard.TypeAsync("number ");

            await Expect(page.Locator("#search")).ToHaveValueAsync("Range number one");
            Assert.Equal("search", await session.FocusAsync());
            Assert.Equal(6, caret);
            Assert.True(await page.EvaluateAsync<bool>("() => window.__search === document.getElementById('search')"), "the field is not the node it was");
            Assert.True(frames.FullPages.Count == 0, frames.Trace());
            Assert.Single(frames.Morphs);
            Assert.Empty(session.PageErrors);
        });

        await session.StepAsync("a shape in place of another inside an svg is a morph of the svg and arrives as a shape", async () =>
        {
            await page.GotoAsync(session.BaseUrl + "/shop/guards");
            await ReadyAsync(page, frames, "Guards");
            await page.EvaluateAsync("() => { window.__group = document.getElementById('group-in-drawing'); }");

            await page.ClickAsync("#reshape");
            await Expect(page.Locator("#drawing > rect")).ToHaveCountAsync(1);

            Assert.Equal(SvgNamespace, await page.EvaluateAsync<string>("() => document.querySelector('#drawing > rect').namespaceURI"));
            Assert.Equal("SVGRectElement", await page.EvaluateAsync<string>("() => document.querySelector('#drawing > rect').constructor.name"));
            Assert.True(await page.EvaluateAsync<bool>("() => window.__group === document.getElementById('group-in-drawing')"), "the group after the shape is not the node it was");
            Assert.True(frames.FullPages.Count == 0, frames.Trace());
            Assert.Single(frames.Morphs);
            Assert.Empty(session.PageErrors);
        });

        await session.StepAsync("a morph steps around everything in its parent that is not the render's to change", async () =>
        {
            // The page loaded again: the inline script's count is the load's alone.
            await page.GotoAsync(session.BaseUrl + "/shop/guards");
            await ReadyAsync(page, frames, "Guards");
            await page.EvaluateAsync(
                """
                () => {
                    document.getElementById('drawn').appendChild(Object.assign(document.createElement('b'), { id: 'mounted', textContent: 'mounted' }));
                    const managed = Object.assign(document.createElement('i'), { id: 'managed', textContent: 'managed' });
                    managed.setAttribute('data-rask-managed', '');
                    document.getElementById('guards').insertBefore(managed, document.getElementById('drawn'));
                    document.getElementById('kept').click();
                    document.getElementById('dialog').showModal();
                    document.getElementById('tip').showPopover();
                    window.__after = document.getElementById('after');
                }
                """);
            var runsBefore = await page.EvaluateAsync<int>("() => window.__inline");

            await page.EvaluateAsync("() => document.getElementById('swap').click()");
            await Expect(page.Locator("#shape")).ToHaveTextAsync("div");
            await page.EvaluateAsync("() => document.getElementById('count').click()");

            await Expect(page.Locator("#counted")).ToHaveTextAsync("counted=1");
            await Expect(page.Locator("#mounted")).ToHaveTextAsync("mounted");
            await Expect(page.Locator("#managed")).ToHaveTextAsync("managed");
            Assert.True(await page.EvaluateAsync<bool>("() => document.getElementById('dialog').matches(':modal')"), "the modal dialog was closed");
            Assert.True(await page.EvaluateAsync<bool>("() => document.getElementById('tip').matches(':popover-open')"), "the popover was closed");
            Assert.True(await page.EvaluateAsync<bool>("() => document.getElementById('kept').checked"), "the reader's checkbox was reset");
            Assert.Equal(SvgNamespace, await page.EvaluateAsync<string>("() => document.getElementById('square').namespaceURI"));
            Assert.Equal(1, runsBefore);
            Assert.Equal(1, await page.EvaluateAsync<int>("() => window.__inline"));
            Assert.Equal(1, await page.EvaluateAsync<int>("() => window.__arrived"));
            Assert.True(await page.EvaluateAsync<bool>("() => window.__after === document.getElementById('after')"), "the node after the morphed parent is not the node it was");
            Assert.True(frames.FullPages.Count == 0, frames.Trace());
            Assert.Equal(["1,1,0,2,1"], frames.Morphs);
            Assert.Empty(session.PageErrors);
        });
    }

    // The page's heading is there and the runtime is on it; what the load carried is forgotten.
    private static async Task ReadyAsync(IPage page, SocketFrames frames, string heading)
    {
        await Expect(page.Locator("#heading")).ToHaveTextAsync(heading);
        await page.WaitForFunctionAsync("() => window.__rask !== undefined || document.querySelector('[data-rask-root]') !== null");
        frames.Clear();
    }
}

/// <summary>A layout with a menu, a header and an outlet, and three pages under it.</summary>
public sealed partial class MorphJourneyApp : Component
{
    protected override Component? HeadAssets => Markup.Title["Shop"];

    protected override string? HtmlLang => "en";

    protected override Component? Render() => Router;
}

[Route("/shop")]
public sealed partial class MorphJourneyLayout(RouteState route) : Component
{
    private int _after;

    protected override Component? HeadAssets => Title[route.Title is { } title ? title + " | Shop" : "Shop"];

    protected override Component? Render() =>
        Div.Id("layout")[
            Nav.Id("menu").Style("display:block;height:120px;overflow-y:auto")[
                // Closed as rendered: the reader opens it, and no render after that knows.
                Details.Id("group")[
                    Summary.Id("group-summary")["Group"],
                    Enumerable.Range(1, 60).Select(n => (Component)Div.Key(n).Style("height:20px")[$"Menu item {n}"]).ToArray()
                ]
            ],
            Header[
                Input.Value(string.Empty).Id("search"),
                Div.Id("crumbs")[
                    Div.Key("list").Id("crumb-list")[
                        route.Title == MorphNewPage.Name ? NavLink.Href(Routes.MorphListPage())["Orders"] : Div["Orders"],
                        Span[">"]
                    ]
                ]
            ],
            Main.Id("main")[Outlet],
            Footer[Button.Id("after-outlet").OnClick(() => _after++)["after"], Span.Id("after-count")[$"after={_after}"]]
        ];
}

[Route("orders")]
[ParentRoute(typeof(MorphJourneyLayout))]
public sealed partial class MorphListPage : Component
{
    protected override string? PageTitle => "Orders";

    protected override Component? Render() =>
    [
        Div[H1.Id("heading")["Orders"], NavLink.Href(Routes.MorphNewPage()).Id("to-new")["New order"]],
        P.Id("rows")["Three orders."],
    ];
}

[Route("orders/new")]
[ParentRoute(typeof(MorphJourneyLayout))]
public sealed partial class MorphNewPage : Component
{
    internal const string Name = "New order";

    private bool _taken;
    private int _saved;

    protected override string? PageTitle => Name;

    protected override Component? Render() =>
    [
        H1.Id("heading")[Name],
        Fieldset[
            // An em in place of a span, before the field nothing binds.
            _taken ? Em.Id("status")["taken"] : Span.Id("status")["free"],
            Input.Value(string.Empty).Id("name"),
            Button.Id("check-slowly").OnClick(CheckSlowly)["check"],
            Button.Id("save").OnClick(() => _saved++)["save"]
        ],
        P.Id("saved")[$"saved={_saved}"],
    ];

    private async Task CheckSlowly()
    {
        await Task.Delay(TimeSpan.FromMilliseconds(500));
        _taken = true;
    }
}

[Route("guards")]
[ParentRoute(typeof(MorphJourneyLayout))]
public sealed partial class MorphGuardsPage : Component
{
    private bool _swapped;
    private bool _reshaped;
    private int _counted;

    protected override string? PageTitle => "Guards";

    protected override Component? Render() =>
    [
        H1.Id("heading")["Guards"],
        Section.Id("guards")[
            _swapped ? Div.Id("shape")["div"] : Span.Id("shape")["span"],
            new MountedElsewhere(),
            Dialog.Id("dialog")["A dialog the reader opened."],
            Div.Id("tip").Popover(Popover.Manual)["A popover the reader opened."],
            Input.Value(string.Empty).Type(InputType.Checkbox).Id("kept").Attributes(("data-rask-persist", "subtree-morph-journey")),
            Script[Raw.Value("window.__inline = (window.__inline || 0) + 1;")],
            Svg[_swapped ? Rect.Id("square").Width("9").Height("9") : Circle.Id("dot").R("5"), G],
            _swapped ? Script[Raw.Value("window.__arrived = (window.__arrived || 0) + 1;")] : null,
            Button.Id("count").OnClick(() => _counted++)["count"]
        ],
        P.Id("after")[$"counted={_counted}"],
        Span.Id("counted")[$"counted={_counted}"],
        Button.Id("swap").OnClick(() => _swapped = true)["swap"],
        Div[Svg.Id("drawing")[_reshaped ? Rect.Width("9").Height("9") : Circle.R("5"), G.Id("group-in-drawing")]],
        Button.Id("reshape").OnClick(() => _reshaped = true)["reshape"],
    ];

    // An element whose children are another renderer's: the render knows it as empty.
    private sealed class MountedElsewhere : Component
    {
        protected override string? TagName => "x-chart";

        protected override bool OpaqueSubtree => true;

        protected override void WriteAttributes(StringBuilder sb) => AppendAttr(sb, "id", "drawn");
    }
}
