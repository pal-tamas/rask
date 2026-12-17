using Microsoft.Playwright;
using Rask.Core;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>
///     A form with a multiple select among its fields, filled in by somebody who does not wait: a pick, and at
///     once a number in the next field.
/// </summary>
/// <remarks>
///     <para>
///         Reported from an app: every pick was answered with the whole document (85 KB where a diff is a few hundred
///         bytes), and the number typed straight after it was empty on the server at save. The unit suites hold the
///         ops; what only a browser holds is that the reply IS a diff on the socket and that what was typed arrives.
///     </para>
///     <para>
///         Two journeys: the form with its toasts last (picks, a refused save, and a second refusal on the page's own
///         clock), and the form whose layout places its toasts before the footer (the second refusal again).
///     </para>
/// </remarks>
public sealed class SelectPickKeepsTypingTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private const string Trigger = "[data-ui-select-button]";

    private static ILocator Option(IPage page, string name) =>
        page.Locator("[data-ui-option]").Filter(new() { HasText = name });

    // Waits for the page to have HEARD that the list is open before anything is pressed in it. Escape pressed
    // before the reply to the opening lands is another matter, and not this suite's: that reply says "open", the
    // runtime opens the list the reader has just closed, and the two toggles chase each other (reported).
    private static async Task OpenListAsync(IPage page)
    {
        await page.ClickAsync(Trigger);
        await Expect(page.Locator(Trigger)).ToHaveAttributeAsync("aria-expanded", "true");
    }

    private async Task<(HookSession Session, SocketFrames Frames)> OpenAsync<TPage>(string journey, Func<IPage, Task>? beforeLoad = null)
        where TPage : Component
    {
        SocketFrames? frames = null;
        var session = await HookSession.OpenAsync<TPage>(
            playwright,
            beforeLoad: page =>
            {
                frames = SocketFrames.Of(page);
                return beforeLoad?.Invoke(page) ?? Task.CompletedTask;
            },
            journey: journey);
        await Expect(session.Page.Locator("#ready")).ToHaveTextAsync("ready");
        // That text is the first page's, and says nothing of the socket: it is up before a journey counts or stops
        // the page's clock (SocketHello).
        await frames!.OpenedAsync();

        return (session, frames);
    }

    [Fact]
    public async Task Picks_and_refusals_are_answered_with_diffs_what_was_typed_reaches_the_save_and_each_toast_keeps_its_own_time()
    {
        var (session, frames) = await OpenAsync<PistolFormPage>(nameof(SelectPickKeepsTypingTests));
        await using var closing = session;
        var page = session.Page;

        await session.StepAsync("every pick is answered with a diff and the number typed straight after reaches the save", async () =>
        {
            await page.GetByLabel("Name").FillAsync("Range one");
            frames.Clear();

            await OpenListAsync(page);
            await Option(page, "Glock").ClickAsync();
            await Option(page, "Beretta").ClickAsync();
            await Option(page, "Beretta").ClickAsync();
            await page.Keyboard.PressAsync("Escape");
            await page.GetByLabel("Size").FillAsync("600");
            await page.ClickAsync("#save");

            await Expect(page.Locator("#saved")).ToHaveTextAsync("Range one|Glock|600");
            Assert.True(frames.FullPages.Count == 0, "A pick was answered with the whole document:" + Environment.NewLine + frames.Trace());
            Assert.InRange(frames.LargestReply, 1, 4_000);
        });

        await session.StepAsync("a refused save is answered with a diff and its toast shows", async () =>
        {
            // Glock and 600 are still in the form from the step before: only the name changes, to one the save refuses.
            await page.GetByLabel("Name").FillAsync("taken");
            frames.Clear();

            await page.ClickAsync("#save");

            await Expect(page.Locator("[data-ui-toast]")).ToContainTextAsync("That name is taken.");
            await Expect(page.Locator("#saved")).ToHaveTextAsync("Range one|Glock|600");
            Assert.True(frames.FullPages.Count == 0, "The refusal was answered with the whole document:" + Environment.NewLine + frames.Trace());
        });

        await session.StepAsync("a second refusal while the first toast is up shows for its own five seconds", async () =>
        {
            // Loaded again with the page's clock the test's and its frames counted. The form holds an edit, so the
            // browser asks before it lets the page go: the step lets it.
            page.Dialog += (_, dialog) => { _ = dialog.AcceptAsync(); };
            var hello = SocketHello.Watch(page);
            await CountFramesOnATestClock(page);
            await page.GotoAsync(session.BaseUrl + "/");
            await Expect(page.Locator("#ready")).ToHaveTextAsync("ready");
            await hello.SentAsync();

            await SecondRefusalShowsForItsOwnTimeAsync(page);
        });
    }

    [Fact]
    public async Task A_second_refusal_shows_for_its_own_five_seconds_when_the_toasts_stand_before_the_footer()
    {
        var (session, _) = await OpenAsync<PistolFormToastBeforeFooterPage>(
            nameof(SelectPickKeepsTypingTests) + "-toast-before-footer", CountFramesOnATestClock);
        await using var closing = session;

        await session.StepAsync("a second refusal while the first toast is up shows for its own five seconds", () => SecondRefusalShowsForItsOwnTimeAsync(session.Page));
    }

    // The five seconds are counted by the page's own timers, so the page's clock is the test's here: it stands
    // still while the browser is driven and moves only by what the test runs it for. On the wall clock the second
    // save had 1.5 s to land after a 3.5 s sleep, and the last look 2 s after a 3 s one — which a busy machine
    // does not have.
    private static async Task SecondRefusalShowsForItsOwnTimeAsync(IPage page)
    {
        var toasts = page.Locator("[data-ui-toast-dialog]");
        await page.GetByLabel("Name").FillAsync("taken");
        await OpenListAsync(page);
        await Option(page, "Glock").ClickAsync();
        await page.Keyboard.PressAsync("Escape");
        await page.GetByLabel("Size").FillAsync("600");
        await PageClock.StopAsync(page);
        await page.ClickAsync("#save");
        await Expect(page.Locator("#refused")).ToHaveTextAsync("refused=1");
        await Expect(toasts).ToHaveCountAsync(1);

        await page.Clock.RunForAsync(3_500);
        await page.ClickAsync("#save");
        await Expect(page.Locator("#refused")).ToHaveTextAsync("refused=2");
        await Expect(toasts).ToHaveCountAsync(2);
        await page.Mouse.MoveAsync(5, 5);
        var sent = await SentFrames.SoFarAsync(page);
        await page.Clock.RunForAsync(3_000);
        var sentAsTheFirstOnesTimeRanOut = await SentFrames.SoFarAsync(page) - sent;
        await Expect(toasts).ToHaveCountAsync(1);
        await page.Clock.RunForAsync(2_500);

        // Toasts stack, each on its own time. 6.5 s after the first toast, 3 s after the second: the first one's time
        // is up — its close was pressed, a frame the page sent — and the second's is not. At 5.5 s it has gone too.
        Assert.True(sentAsTheFirstOnesTimeRanOut > 0, "the first toast's close was never pressed as its time ran out");
        await Expect(toasts).ToHaveCountAsync(0);
    }

    private static async Task CountFramesOnATestClock(IPage page)
    {
        await SentFrames.Count(page);
        await PageClock.Install(page);
    }
}

/// <summary>The same form in a layout that places its toasts before the footer, where a toast arriving moves a sibling.</summary>
public sealed partial class PistolFormToastBeforeFooterPage : PistolFormPage
{
    protected override bool ToastLast => false;
}

/// <summary>The reported form: a name, a multiple listbox, a number, each validated beside itself, and a save that can refuse.</summary>
public partial class PistolFormPage : Component
{
    protected virtual bool ToastLast => true;

    private static readonly string[] Pistols =
    [
        "Glock", "Beretta", "Walther", "Sig Sauer", "Colt", "Ruger", "Smith & Wesson", "Heckler & Koch", "CZ",
        "Springfield", "Taurus", "Kimber", "Steyr",
    ];

    private readonly Draft _form = new();
    private string _saved = string.Empty;
    private int _refusals;

    protected override Component? HeadAssets => Markup.Title["pistols"];

    protected override string? HtmlLang => "en";

    protected override Component? Render() => Div[
        Header[Nav[A.Href("/")["Home"]], H1["Ranges"]],
        Main[
            Form.Model(_form).OnSubmit(Save).ConfirmLeave("Leave without saving?")[
                Ui.Field[
                    Ui.Label["Name"],
                    Ui.Input.Bind(() => _form.Name).ShowValidation(false).Validate(name => name.Length > 0 ? [] : ["Required"]),
                    Ui.Error
                ],
                Ui.Field[
                    Ui.Label["Pistols"],
                    Ui.Select.Bind(() => _form.Picked).Listbox.Multiple().Placeholder("Choose…").ShowValidation(false)
                        .Validate(picked => picked.Count > 0 ? [] : ["Required"])[
                        Pistols.Select(pistol => Ui.SelectOption.Key(pistol).Value(pistol)[pistol])
                    ],
                    Ui.Error
                ],
                Ui.Field[
                    Ui.Label["Size"],
                    Ui.Input.Bind(() => _form.Size).Type(InputType.Number).ShowValidation(false).Validate(size => size is >= 1 ? [] : ["Required"]),
                    Ui.Error
                ],
                Ui.Button.Primary.Submit.Id("save")["Save"]
            ],
            P.Id("saved")[_saved],
            P.Id("refused")[$"refused={_refusals}"]
        ],
        ToastLast ? null : Ui.Toast,
        Footer[P.Id("ready")["ready"]],
        ToastLast ? Ui.Toast : null
    ];

    private void Save()
    {
        if (string.Equals(_form.Name, "taken", StringComparison.Ordinal))
        {
            _refusals++;
            Toast.Error("That name is taken.");
            return;
        }

        _saved = $"{_form.Name}|{string.Join(',', _form.Picked)}|{_form.Size}";
    }

    private sealed class Draft
    {
        public string Name { get; set; } = string.Empty;

        public List<string> Picked { get; set; } = [];

        public int? Size { get; set; }
    }
}
