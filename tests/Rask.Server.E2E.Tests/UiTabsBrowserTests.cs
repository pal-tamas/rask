using System.Text.RegularExpressions;
using Microsoft.Playwright;
using Rask.Core;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>
///     <c>Ui.Tabs</c> on a live SERVER page: a tab is selected, and its panel shown, in the browser — as Flux's
///     script does it — and the server hears only the row's value, when its binding says, or a callback the page
///     gave it.
/// </summary>
/// <remarks>
///     The socket is watched in both directions. The long form both apps build as tabs is walked too: fields typed
///     on a tab that is no longer shown stay in the form and are submitted, and a save that is refused opens the tab
///     with the first mistake — also when that is the tab the page rendered first, which no diff would say.
///     <para>
///         One journey over one host: every row of tabs, a render meanwhile and leaving the page untouched on one
///         load; the long form's two refused saves on a second; a tab chosen in a form that asks before it is left on
///         a third. Each step starts from what the one before left.
///     </para>
/// </remarks>
public sealed class UiTabsBrowserTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    // Counts every time a dialog of the page is opened as a question, so one that came and went is still seen.
    private const string CountsQuestions = """
        () => {
            window.__questions = 0;
            const show = HTMLDialogElement.prototype.showModal;
            HTMLDialogElement.prototype.showModal = function () { window.__questions++; return show.call(this); };
        }
        """;

    // aria-selected of each tab, each tab's tabindex, and the tab that has focus.
    private const string Row = """
        id => {
            const tabs = [...document.querySelectorAll('#' + id + ' [role=tab]')];
            return tabs.map(t => t.getAttribute('aria-selected')).join(' ') + '|' + tabs.map(t => t.getAttribute('tabindex')).join(' ')
                + '|' + (document.activeElement.getAttribute('data-rask-tab') || '');
        }
        """;

    [Fact]
    public async Task A_tab_is_chosen_in_the_browser_and_the_server_hears_only_what_its_row_and_its_form_ask_for()
    {
        Socket? watch = null;
        await using var session = await HookSession.OpenAsync<TabsBrowserPage>(playwright, beforeLoad: page =>
        {
            watch = new Socket(page);
            return Task.CompletedTask;
        }, journey: nameof(UiTabsBrowserTests));
        var page = session.Page;
        var socket = watch!;
        var confirms = 0;
        page.Dialog += (_, dialog) => { Interlocked.Increment(ref confirms); _ = dialog.DismissAsync(); };

        await session.StepAsync("a tab pressed or reached by an arrow is selected in the browser and sends the server nothing", async () =>
        {
            // The socket is up and its hello is in the count: from here on the socket is watched, and a press made
            // from here is answered over an open socket.
            await socket.SettledAsync(session);

            await page.ClickAsync("#own [role=tab] >> nth=1");
            await Expect(page.Locator("#own [role=tabpanel]:not([hidden])")).ToHaveTextAsync("Your email.");
            await page.Keyboard.PressAsync("ArrowRight");
            await page.Keyboard.PressAsync("ArrowRight");

            // A press and two arrows, the second around the end: not one frame, and everything a reader of the markup reads moved.
            Assert.Equal((0, 0), socket.Frames());
            Assert.Equal("true false false|0 -1 -1|profile", await page.EvaluateAsync<string>(Row, "own"));
            await Expect(page.Locator("#own [role=tabpanel][data-selected][tabindex='0']")).ToHaveTextAsync("Your name.");
            await Expect(page.Locator("#own [role=tabpanel][hidden]")).ToHaveCountAsync(2);
        });

        await session.StepAsync("a match find-in-page is about to reveal selects its tab in the browser", async () =>
        {
            socket.Mark();

            await page.EvaluateAsync(
                "() => document.querySelector('#findable [role=tabpanel][hidden=until-found]').dispatchEvent(new Event('beforematch', {bubbles: true}))");

            await Expect(page.Locator("#findable [role=tab] >> nth=1")).ToHaveAttributeAsync("aria-selected", "true");
            await Expect(page.Locator("#findable [role=tabpanel]:not([hidden])")).ToHaveTextAsync("Found here.");
            await Expect(page.Locator("#findable [role=tabpanel][hidden=until-found]")).ToHaveCountAsync(1);
            Assert.Equal((0, 0), socket.Frames());
        });

        await session.StepAsync("a bound row says nothing until the reader's next action and then the page has the tab", async () =>
        {
            socket.Mark();

            await page.ClickAsync("#bound [role=tab] >> nth=2");
            await page.ClickAsync("#bound [role=tab] >> nth=1");
            var before = socket.Frames();
            await page.ClickAsync("#tick");

            Assert.Equal((0, 0), before);
            await Expect(page.Locator("#bound-says")).ToHaveTextAsync("board");
            await Expect(page.Locator("#bound [role=tab] >> nth=1")).ToHaveAttributeAsync("data-selected", "");
        });

        await session.StepAsync("a live row and one the page listens to tell it at once, with one frame a choice", async () =>
        {
            await socket.MarkWhenQuietAsync(page);

            await page.ClickAsync("#live [role=tab] >> nth=1");
            await Expect(page.Locator("#live-says")).ToHaveTextAsync("board");
            var live = socket.Frames().Sent;
            await page.ClickAsync("#heard [role=tab] >> nth=1");
            await Expect(page.Locator("#heard-says")).ToHaveTextAsync("board");

            Assert.Equal(1, live);
            Assert.Equal(2, socket.Frames().Sent);
            await Expect(page.Locator("#heard [role=tab] >> nth=1")).ToHaveAttributeAsync("aria-selected", "true");
        });

        await session.StepAsync("a page that does not take the tab the reader chose has the last word", async () =>
        {
            // The page holds the board the previous step chose, and refuses the timeline.
            await page.ClickAsync("#heard [role=tab] >> nth=2");

            await Expect(page.Locator("#heard-says")).ToHaveTextAsync("board, refused 1");
            await Expect(page.Locator("#heard [role=tab] >> nth=1")).ToHaveAttributeAsync("aria-selected", "true");
            await Expect(page.Locator("#heard [role=tab][data-selected]")).ToHaveCountAsync(1);
        });

        await session.StepAsync("a row given a value and no callback keeps the reader's tab when the page is rendered again", async () =>
        {
            await socket.MarkWhenQuietAsync(page);
            await page.ClickAsync("#valued [role=tab] >> nth=1");
            var pressed = socket.Frames();

            // The bound row's action left the page ticked once.
            await page.ClickAsync("#tick");
            await Expect(page.Locator("#tick")).ToHaveTextAsync("Ticked 2");
            await page.ClickAsync("#tick");

            // The value is where the row starts; the press is the browser's, and two renders of the page later it stands.
            Assert.Equal((0, 0), pressed);
            await Expect(page.Locator("#tick")).ToHaveTextAsync("Ticked 3");
            Assert.Equal("false true false|-1 0 -1|", await page.EvaluateAsync<string>(Row, "valued"));
            await Expect(page.Locator("#valued [role=tabpanel]:not([hidden])")).ToHaveTextAsync("Your email, 3.");
            await Expect(page.Locator("#valued [role=tabpanel][data-selected]")).ToHaveCountAsync(1);
        });

        await session.StepAsync("the tab the reader chose stands when the page is rendered again", async () =>
        {
            await page.ClickAsync("#own [role=tab] >> nth=2");

            await page.ClickAsync("#tick");

            await Expect(page.Locator("#tick")).ToHaveTextAsync("Ticked 4");
            await Expect(page.Locator("#own [role=tab] >> nth=2")).ToHaveAttributeAsync("aria-selected", "true");
            await Expect(page.Locator("#own [role=tabpanel]:not([hidden])")).ToHaveTextAsync("Your plan.");
        });

        await session.StepAsync("a form whose tabs nobody touched is left without a question", async () =>
        {
            await page.EvaluateAsync(CountsQuestions);

            await page.ClickAsync("#away");

            // The address is asked for until it is the destination: an event that is waited for can have gone by already.
            await Expect(page).ToHaveURLAsync(new Regex("/elsewhere$"));
            Assert.Equal(0, await page.EvaluateAsync<int>("() => window.__questions"));
            Assert.Equal(0, Volatile.Read(ref confirms));
        });

        await session.StepAsync("on a fresh load a refused save opens the tab the page rendered first though no diff says so", async () =>
        {
            await socket.LoadAsync(session);
            await page.ClickAsync("#form [role=tab] >> nth=2");
            await page.FillAsync("#plan", "pro");

            await page.ClickAsync("#save");

            await Expect(page.Locator("#saved")).ToHaveTextAsync("refused: name");
            await Expect(page.Locator("#form [role=tab] >> nth=0")).ToHaveAttributeAsync("aria-selected", "true");
            await Expect(page.Locator("#name")).ToBeVisibleAsync();
            await Expect(page.Locator("#plan")).ToHaveValueAsync("pro");
        });

        await session.StepAsync("a long form in tabs keeps what was typed on every tab and a refused save opens the tab with the mistake", async () =>
        {
            await socket.MarkWhenQuietAsync(page);
            await page.FillAsync("#name", "Ada");
            await page.ClickAsync("#form [role=tab] >> nth=2");
            await page.FillAsync("#plan", "pro");
            var typing = socket.Frames();

            await page.ClickAsync("#save");

            // Nothing was sent while the reader typed on two tabs; the save found the middle one empty and opened it.
            Assert.Equal((0, 0), typing);
            await Expect(page.Locator("#saved")).ToHaveTextAsync("refused: email");
            await Expect(page.Locator("#form [role=tab] >> nth=1")).ToHaveAttributeAsync("aria-selected", "true");
            await Expect(page.Locator("#email")).ToBeVisibleAsync();
            await Expect(page.Locator("#name")).ToHaveValueAsync("Ada");
            await Expect(page.Locator("#plan")).ToHaveValueAsync("pro");
            await page.FillAsync("#email", "ada@example.com");
            await page.ClickAsync("#save");
            await Expect(page.Locator("#saved")).ToHaveTextAsync("saved: Ada, ada@example.com, pro");
        });

        await session.StepAsync("on a fresh load a tab chosen in a form that asks before it is left is no unsaved change, even when bound", async () =>
        {
            await socket.LoadAsync(session);
            await page.EvaluateAsync(CountsQuestions);

            await page.ClickAsync("#guarded [role=tab] >> nth=1");
            await page.ClickAsync("#guarded [role=tab] >> nth=0");
            await page.ClickAsync("#away");

            await Expect(page).ToHaveURLAsync(new Regex("/elsewhere$"));
            Assert.Equal(0, await page.EvaluateAsync<int>("() => window.__questions"));
            Assert.Equal(0, Volatile.Read(ref confirms));
        });
    }

    // The page's socket, counted from the moment the page and its hooks are in, across the loads of a journey.
    private sealed class Socket
    {
        private readonly int[] _counts = new int[2];
        private SocketHello _hello;
        private (int Sent, int Received) _before;

        // Before the page loads anything: the counter first, so a hello is in the count once it is said to have gone.
        public Socket(IPage page)
        {
            page.WebSocket += (_, socket) =>
            {
                socket.FrameSent += (_, _) => Interlocked.Increment(ref _counts[0]);
                socket.FrameReceived += (_, _) => Interlocked.Increment(ref _counts[1]);
            };
            _hello = SocketHello.Watch(page);
        }

        /// <summary>Waits for the hooks and the socket's hello, and counts from there.</summary>
        public async Task SettledAsync(HookSession session)
        {
            await session.HooksLoadedAsync();
            await _hello.SentAsync();
            Mark();
        }

        /// <summary>Loads the page afresh, on a socket of its own, and counts from once it has settled.</summary>
        public async Task LoadAsync(HookSession session)
        {
            _hello = SocketHello.Watch(session.Page);
            await session.Page.GotoAsync(session.BaseUrl + "/");
            await SettledAsync(session);
        }

        /// <summary>Counts from here.</summary>
        public void Mark() => _before = Counts();

        /// <summary>
        ///     Counts from once the socket has been quiet for a moment: what answers the step before, an
        ///     acknowledgement a beat behind its render, is not this step's.
        /// </summary>
        public async Task MarkWhenQuietAsync(IPage page)
        {
            (int Sent, int Received) seen;
            do
            {
                seen = Counts();
                await page.WaitForTimeoutAsync(300);
            }
            while (seen != Counts());

            _before = seen;
        }

        /// <summary>Frames sent and received since the count was last started.</summary>
        public (int Sent, int Received) Frames()
        {
            var now = Counts();
            return (now.Sent - _before.Sent, now.Received - _before.Received);
        }

        private (int Sent, int Received) Counts() => (Volatile.Read(ref _counts[0]), Volatile.Read(ref _counts[1]));
    }
}

/// <summary>Tab rows held each way a page can hold one, and a form whose fields are spread over three tabs.</summary>
public sealed partial class TabsBrowserPage : Component
{
    private readonly View _view = new();
    private readonly Profile _profile = new();
    private readonly Draft _draft = new();
    private int _ticks;
    private int _refused;
    private string _heard = "list";
    private string _saved = "";

    protected override Component? HeadAssets => [Markup.Title["tabs in the browser"], Markup.Style[Raw.Value(UiStylesheet.Css)]];

    protected override string? HtmlLang => "en";

    protected override Component? Render() =>
        Div.Style("width:480px;margin:16px")[
            Button.Id("tick").OnClick(() => _ticks++)[$"Ticked {_ticks}"],
            Div.Id("own")[Ui.TabGroup.Key("own")[
                Ui.Tabs[Ui.Tab.Name("profile")["Profile"], Ui.Tab.Name("account")["Account"], Ui.Tab.Name("billing")["Billing"]],
                Ui.TabPanel.Name("profile")["Your name."],
                Ui.TabPanel.Name("account")["Your email."],
                Ui.TabPanel.Name("billing")["Your plan."]
            ]],
            Div.Id("valued")[Ui.TabGroup.Key("valued")[
                Ui.Tabs.Value("profile")[Ui.Tab.Name("profile")["Profile"], Ui.Tab.Name("account")["Account"], Ui.Tab.Name("billing")["Billing"]],
                Ui.TabPanel.Name("profile")[$"Your name, {_ticks}."],
                Ui.TabPanel.Name("account")[$"Your email, {_ticks}."],
                Ui.TabPanel.Name("billing")[$"Your plan, {_ticks}."]
            ]],
            Div.Id("bound")[Views(Ui.Tabs.Key("bound").Segmented.Bind(() => _view.Deferred))],
            P.Id("bound-says")[_view.Deferred],
            Div.Id("live")[Views(Ui.Tabs.Key("live").Segmented.Bind(() => _view.Live).Live())],
            P.Id("live-says")[_view.Live],
            Div.Id("heard")[Views(Ui.Tabs.Key("heard").Segmented.Value(_heard).OnChange(Heard))],
            P.Id("heard-says")[_refused == 0 ? _heard : $"{_heard}, refused {_refused}"],
            Div.Id("findable")[Ui.TabGroup.Key("findable").Findable()[
                Ui.Tabs[Ui.Tab.Name("shown")["Shown"], Ui.Tab.Name("found")["Found"]],
                Ui.TabPanel.Name("shown")["Shown here."],
                Ui.TabPanel.Name("found")["Found here."]
            ]],
            P.Id("saved")[_saved],
            Div.Id("form")[Form.Model(_profile).OnSubmit(Save)[
                Ui.TabGroup.Key("form")[
                    Ui.Tabs.Bind(() => _view.Form)[Ui.Tab.Name("name")["Name"], Ui.Tab.Name("email")["Email"], Ui.Tab.Name("plan")["Plan"]],
                    Ui.TabPanel.Name("name")[Ui.Input.Bind(() => _profile.Name).Label("Name").Id("name")],
                    Ui.TabPanel.Name("email")[Ui.Input.Bind(() => _profile.Email).Label("Email").Id("email")],
                    Ui.TabPanel.Name("plan")[Ui.Input.Bind(() => _profile.Plan).Label("Plan").Id("plan")]
                ],
                Ui.Button.Submit.Id("save")["Save"]
            ]],
            Div.Id("guarded")[Form.Model(_draft).OnSubmit(_ => { }).NoValidate(true).ConfirmLeave("Leave without saving?")[
                Views(Ui.Tabs.Key("guarded").Segmented.Bind(() => _draft.View))
            ]],
            NavLink.Href("/elsewhere").Id("away")["Elsewhere"],
            Ui.ConfirmLeave.Stay("Stay").Leave("Leave")
        ];

    private static Component Views(UiTabs row) =>
        row[Ui.Tab.Name("list")["List"], Ui.Tab.Name("board")["Board"], Ui.Tab.Name("timeline")["Timeline"]];

    // The page's own rule: the timeline is not to be had.
    private void Heard(string view)
    {
        if (string.Equals(view, "timeline", StringComparison.Ordinal))
        {
            _refused++;
            return;
        }

        _heard = view;
    }

    private void Save(Profile profile)
    {
        var missing = string.IsNullOrEmpty(profile.Name) ? "name" : string.IsNullOrEmpty(profile.Email) ? "email" : null;
        if (missing is null)
        {
            _saved = $"saved: {profile.Name}, {profile.Email}, {profile.Plan}";
            return;
        }

        _view.Form = missing;
        _saved = "refused: " + missing;
    }

    private sealed class View
    {
        public string Deferred { get; set; } = "list";

        public string Live { get; set; } = "list";

        public string Form { get; set; } = "name";
    }

    private sealed class Draft
    {
        public string View { get; set; } = "list";
    }

    private sealed class Profile
    {
        public string Name { get; set; } = "";

        public string Email { get; set; } = "";

        public string Plan { get; set; } = "";
    }
}
