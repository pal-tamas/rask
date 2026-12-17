using Microsoft.Playwright;
using Rask.Core;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>
///     A toast arriving, leaving and stacking beside another, on the socket: each is a diff, wherever the layout
///     placed <c>Ui.Toast</c>.
/// </summary>
/// <remarks>
///     <para>
///         Reported from an app whose every save and delete says so in a toast: on a form of ONE field the refusal's
///         toast cost 33,648 bytes arriving and 31,296 leaving, each the whole document. <c>Ui.Toast</c> drew nothing
///         until there was a toast, so its popover came and went among the layout's children, and a child that
///         arrives before a sibling is a change by position. The host stays on the page now, closed and empty.
///     </para>
///     <para>
///         One journey over one page: the closed host, a toast arriving and leaving by itself, then a second stacking
///         beside the first. That each is a diff wherever the outlet stands is proven frame by frame in
///         <c>KitStateChangesAreDiffsTests</c>; what is here is the browser's half and the bytes on the real socket.
///     </para>
/// </remarks>
public sealed class ToastIsADiffTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private const string Toast = "[data-ui-toast]";

    [Fact]
    public async Task A_toast_arriving_leaving_and_taking_anothers_place_is_a_diff_and_the_empty_host_takes_no_room()
    {
        SocketFrames? watched = null;
        await using var session = await HookSession.OpenAsync<OneFieldToastPage>(
            playwright,
            beforeLoad: opened =>
            {
                watched = SocketFrames.Of(opened);
                return Task.CompletedTask;
            },
            journey: nameof(ToastIsADiffTests));
        var page = session.Page;
        var frames = watched!;
        await Expect(page.Locator("#ready")).ToHaveTextAsync("ready");
        // The field is Live, so the name is with the page before Save: the frames counted after this are the toast's alone.
        await page.GetByLabel("Name").FillAsync("taken");
        await page.Keyboard.PressAsync("Tab");
        await Expect(page.Locator("#heard")).ToHaveTextAsync("taken");

        await session.StepAsync("with no toast the host is on the page, closed, and takes no room", async () =>
        {
            var shape = await page.Locator(Toast).EvaluateAsync<string>(
                "e => [e.matches(':popover-open'), getComputedStyle(e).display].join(' ')");

            Assert.Equal("false none", shape);
        });

        await session.StepAsync("a toast arriving and leaving are each answered with a diff", async () =>
        {
            frames.Clear();

            await page.ClickAsync("#save");
            await Expect(page.Locator(Toast)).ToContainTextAsync("That name is taken.");
            var shown = await page.Locator(Toast).EvaluateAsync<bool>("e => e.matches(':popover-open')");
            var arriving = frames.LargestReply;
            frames.Clear();
            await Expect(page.Locator(Toast + " [data-ui-toast-dialog]")).ToHaveCountAsync(0, new() { Timeout = 6_000 });
            await Expect(page.Locator("#heard")).ToHaveTextAsync("taken");

            Assert.True(shown);
            Assert.False(await page.Locator(Toast).EvaluateAsync<bool>("e => e.matches(':popover-open')"));
            Assert.True(frames.FullPages.Count == 0, "The toast leaving was answered with the whole document:" + Environment.NewLine + frames.Trace());
            Assert.InRange(arriving, 1, 4_000);
            Assert.InRange(frames.LargestReply, 1, 1_000);
        });

        await session.StepAsync("a second toast stacks beside the first and plays its own entrance", async () =>
        {
            await page.ClickAsync("#save");
            await Expect(page.Locator(Toast)).ToContainTextAsync("That name is taken.");
            await page.Locator(Toast + " [data-ui-toast-dialog]").EvaluateAsync("e => e.dataset.first = 'yes'");

            await page.ClickAsync("#save");

            // A new node, not the first one patched: its entrance animation and its countdown are its own. (The first,
            // a one-second toast, may already have gone by itself on a slow machine: how many stand is not this step's.)
            await Expect(page.Locator(Toast + " [data-ui-toast-dialog]:not([data-first])")).ToHaveCountAsync(1);
        });
    }
}

/// <summary>The reported form: one field in a guarded form, a save that only refuses, and the toasts placed before a footer.</summary>
public sealed partial class OneFieldToastPage : Component
{
    private readonly Draft _form = new();

    protected override Component? HeadAssets => Markup.Title["one field"];

    protected override string? HtmlLang => "en";

    protected override Component? Render() => Div[
        Header[Nav[A.Href("/")["Home"]], H1["Destinations"]],
        Main[
            Form.Model(_form).OnSubmit(() => Toast.Error("That name is taken.").For(TimeSpan.FromSeconds(1))).ConfirmLeave("Leave without saving?")[
                Ui.Field[
                    Ui.Label.Badge("Required")["Name"],
                    Ui.Input.Bind(() => _form.Name).Live().MaxLength(40).ShowValidation(false).Validate(name => name.Length > 0 ? [] : ["Required"]),
                    Ui.Error
                ],
                Ui.Button.Primary.Submit.Id("save")["Save"]
            ],
            P.Id("heard")[_form.Name]
        ],
        Ui.Toast,
        Footer[P.Id("ready")["ready"]]
    ];

    private sealed class Draft
    {
        public string Name { get; set; } = string.Empty;
    }
}
