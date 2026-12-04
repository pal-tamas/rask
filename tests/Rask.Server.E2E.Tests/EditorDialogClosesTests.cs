using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Microsoft.Playwright;
using Rask.Core;
using Rask.Core.Routing;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>
///     A list's editor dialog at the list's own address (<c>?edit=</c>), drawn as the apps that reported it draw it:
///     open while the address names a row, its close taking the key out (<c>Go.To(list).Replacing()</c>), its cancel a
///     link back to the list, its form guarded by <c>Ui.ConfirmLeave</c>. Every way the reader closes it closes it,
///     every time.
/// </summary>
/// <remarks>
///     Found as "the cross and Cancel do not always close it" (2026-11-09): a double press on the cross with something
///     typed or picked. The first press asks the leave guard's question; the second landed on that question's backdrop
///     and was taken as a press outside, which answered "stay" before the question had faded in.
///     <para>
///         One journey over one host: on a still page, the double presses, every way of closing, a reader working at
///         random and the kit's own <c>Ui.EditorDialog</c>; then, reloaded with the app rendering around the list every
///         100 ms, the ways that race it and the random reader again.
///     </para>
/// </remarks>
public sealed class EditorDialogClosesTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private const string Editor = "dialog[data-rask-modal-open]";

    private const string Cross = Editor + " button[aria-label='Close modal']";

    private const string Cancel = "[data-ui-form-buttons] a";

    private const string Leave = "#ui-confirm-leave";

    private static readonly string[] Presses = ["x", "cancel", "escape", "double-x", "double-cancel"];

    [Fact]
    public async Task The_editor_dialog_closes_every_time_the_reader_closes_it_on_a_still_page_and_on_one_rendering_around_it()
    {
        EditorDialogScene.Ticking = "";
        await using var session = await HookSession.OpenAsync<EditorDialogApp>(
            playwright, path: "/drivers", journey: nameof(EditorDialogClosesTests));
        var page = session.Page;
        await ListedAsync(session);

        await session.StepAsync("a double press on the x of an edited editor asks once, and leaving closes it every time",
            () => DoublePressAnEditedEditorAsync(session, "x"));
        await session.StepAsync("a double press on the cancel of an edited editor closes it without asking, every time",
            () => DoublePressAnEditedEditorAsync(session, "cancel"));

        foreach (var way in new[] { "x", "cancel", "escape", "typed-x", "typed-cancel", "typed-escape", "double-x" })
        {
            await session.StepAsync($"closed by {way}, the editor dialog closes every time", () => CloseTenTimesAsync(session, way));
        }

        await session.StepAsync("a reader working at random (seed 1) closes the editor dialog every time", () => WorkAtRandomAsync(session, seed: 1));

        await session.StepAsync("the kit's editor dialog is found by the name its form gives it and closes by its cross", async () =>
        {
            await page.GotoAsync(session.BaseUrl + "/titled-drivers");
            await session.HooksLoadedAsync();

            await page.ClickAsync("#edit-r1");
            var dialog = page.GetByRole(Microsoft.Playwright.AriaRole.Dialog, new() { Name = "Edit r1" });
            await Expect(dialog).ToBeVisibleAsync();
            await dialog.Locator("button[aria-label='Close modal']").ClickAsync();

            await Expect(dialog).ToBeHiddenAsync();
            await Expect(page).ToHaveURLAsync(session.BaseUrl + "/titled-drivers");
        });

        await session.StepAsync("reloaded, the app around the list renders every 100 ms", async () =>
        {
            EditorDialogScene.Ticking = "around";

            await page.GotoAsync(session.BaseUrl + "/drivers");
            await ListedAsync(session);

            await Expect(page.Locator("#ticks")).Not.ToHaveTextAsync("0");
        });

        foreach (var way in new[] { "x", "cancel", "typed-x" })
        {
            await session.StepAsync($"with the app rendering around it, closed by {way}, the editor dialog closes every time",
                () => CloseTenTimesAsync(session, way));
        }

        await session.StepAsync("with the app rendering around it, a reader working at random (seed 4) closes the editor dialog every time",
            () => WorkAtRandomAsync(session, seed: 4));
    }

    private static async Task ListedAsync(HookSession session)
    {
        await session.HooksLoadedAsync();
        await Expect(session.Page.Locator("#rows")).ToHaveTextAsync("r0 r1 r2");
    }

    private static async Task DoublePressAnEditedEditorAsync(HookSession session, string way)
    {
        var page = session.Page;
        for (var cycle = 0; cycle < 10; cycle++)
        {
            await OpenRowAsync(page, Row(cycle % 3));
            await page.FillAsync("#name", "changed");

            await DoublePressAsync(page, way == "x" ? Cross : Cancel);
            if (way == "x")
            {
                await Expect(page.Locator(Leave)).ToBeVisibleAsync();
                await page.ClickAsync(Leave + " [data-rask-leave=go]");
            }

            await Expect(page.Locator(Editor)).ToBeHiddenAsync();
            await Expect(page).ToHaveURLAsync(session.BaseUrl + "/drivers");
        }
    }

    private static async Task CloseTenTimesAsync(HookSession session, string way)
    {
        var page = session.Page;
        for (var cycle = 0; cycle < 10; cycle++)
        {
            await OpenRowAsync(page, Row(cycle % 3));

            await CloseAsync(page, way);

            await Expect(page.Locator(Editor)).ToBeHiddenAsync();
            await Expect(page).ToHaveURLAsync(session.BaseUrl + "/drivers");
            await Expect(page.Locator(Leave)).ToBeHiddenAsync();
        }
    }

    private static async Task WorkAtRandomAsync(HookSession session, int seed)
    {
        var page = session.Page;
        var random = new Random(seed);
        var done = new List<string>();

        for (var cycle = 0; cycle < 25; cycle++)
        {
            done.Clear();
            var row = Row(random.Next(3));
            done.Add("open " + row);
            await OpenRowAsync(page, row);
            var (typed, picked) = await EditAtRandomAsync(page, random, done);
            var press = Presses[random.Next(Presses.Length)];
            done.Add(press);

            await PressAsync(page, press);
            try
            {
                if ((typed || picked) && !press.EndsWith("cancel", StringComparison.Ordinal))
                {
                    await AnswerAtRandomAsync(page, random, done, typed);
                }

                await Expect(page.Locator(Editor)).ToBeHiddenAsync(new() { Timeout = 4000 });
            }
            catch (PlaywrightException e)
            {
                Assert.Fail("The editor stayed open after: " + string.Join(", ", done) + Environment.NewLine + e.Message);
            }

            await Expect(page).ToHaveURLAsync(session.BaseUrl + "/drivers");
        }
    }

    private static string Row(int n) => "r" + n.ToString(CultureInfo.InvariantCulture);

    private static async Task OpenRowAsync(IPage page, string row)
    {
        await page.ClickAsync("#edit-" + row);
        await Expect(page.Locator(Editor)).ToBeVisibleAsync();
        await Expect(page.Locator("#name")).ToHaveValueAsync(row);
    }

    private static async Task CloseAsync(IPage page, string way)
    {
        var typed = way.StartsWith("typed-", StringComparison.Ordinal);
        if (typed)
        {
            await page.FillAsync("#name", "changed");
        }

        var press = way.Replace("typed-", "", StringComparison.Ordinal);
        await PressAsync(page, press);

        // Cancel is the reader's answer already (ConfirmLeave never asks after it); the cross and Escape ask.
        if (typed && press != "cancel")
        {
            await page.ClickAsync(Leave + " [data-rask-leave=go]");
        }
    }

    // A double press as a hand makes one: the second press a beat after the first, where the first one was — by
    // then on whatever the first press put there.
    private static async Task DoublePressAsync(IPage page, string selector)
    {
        var box = await page.Locator(selector).BoundingBoxAsync();
        Assert.NotNull(box);
        var (x, y) = (box.X + (box.Width / 2), box.Y + (box.Height / 2));
        await page.Mouse.MoveAsync(x, y);
        await page.Mouse.DownAsync(new() { ClickCount = 1 });
        await page.Mouse.UpAsync(new() { ClickCount = 1 });
        await page.WaitForTimeoutAsync(120);
        await page.Mouse.DownAsync(new() { ClickCount = 2 });
        await page.Mouse.UpAsync(new() { ClickCount = 2 });
    }

    private static async Task PressAsync(IPage page, string press)
    {
        switch (press)
        {
            case "x":
                await page.ClickAsync(Cross);
                break;
            case "cancel":
                await page.ClickAsync(Cancel);
                break;
            case "double-x":
                await DoublePressAsync(page, Cross);
                break;
            case "double-cancel":
                await DoublePressAsync(page, Cancel);
                break;
            default:
                await page.FocusAsync("#name");
                await page.Keyboard.PressAsync("Escape");
                break;
        }
    }

    // Typed into, picked in a list the page draws, a save the model refused: each now and then. Says whether the form
    // was typed into (a refused save empties the name first) and whether something was picked.
    private static async Task<(bool Typed, bool Picked)> EditAtRandomAsync(IPage page, Random random, List<string> done)
    {
        var typed = false;
        var picked = false;
        if (random.Next(3) == 0)
        {
            done.Add("type");
            await page.FillAsync("#name", "changed");
            typed = true;
        }

        if (random.Next(3) == 0)
        {
            done.Add("pick");
            await page.ClickAsync("#kind [data-ui-select-button]");
            await page.Locator("#kind [data-ui-option]").Nth(random.Next(2)).ClickAsync();
            picked = true;
        }

        if (random.Next(5) == 0)
        {
            done.Add("refused save");
            await page.FillAsync("#name", "");
            await page.ClickAsync("[data-ui-form-buttons] button[type=submit]");
            await Expect(page.Locator("#name")).ToHaveAttributeAsync("aria-invalid", "true");
            typed = true;
        }

        return (typed, picked);
    }

    // Asked whether to leave: staying once now and then, and closing again with the cross; then leaving. A form typed
    // into is always asked about (every `input` counts, rask-leave.ts). One only picked in is unsaved once the pick's
    // render marks it, so a press that beats that render closes it unasked: it gets a moment to ask, no more.
    private static async Task AnswerAtRandomAsync(IPage page, Random random, List<string> done, bool typed)
    {
        try
        {
            await Expect(page.Locator(Leave)).ToBeVisibleAsync(new() { Timeout = typed ? 5_000 : 500 });
        }
        catch (PlaywrightException) when (!typed)
        {
            return;
        }

        if (random.Next(3) == 0)
        {
            done.Add("stay, then x");
            await page.ClickAsync(Leave + " .flex button:not([data-rask-leave])");
            await Expect(page.Locator(Leave)).ToBeHiddenAsync();
            await page.ClickAsync(Cross);
            await Expect(page.Locator(Leave)).ToBeVisibleAsync();
        }

        done.Add("leave");
        await page.ClickAsync(Leave + " [data-rask-leave=go]");
    }
}

public sealed class EditorDialogRow
{
    [Required]
    public string Name { get; set; } = "";

    public string? Kind { get; set; }
}

/// <summary>What pushes renders while the reader works: nothing, or the app around the page every 100 ms.</summary>
public static class EditorDialogScene
{
    private static volatile string _ticking = "";

    public static string Ticking
    {
        get => _ticking;
        set => _ticking = value;
    }
}

/// <summary>The app as the reporting apps lay it out: a router, and the leave guard's dialog beside it.</summary>
public sealed partial class EditorDialogApp : Component
{
    private PumpTicker? _ticker;
    private int _ticks;

    protected override Component? HeadAssets => Markup.Title["editor dialog"];

    protected override string? HtmlLang => "en";

    protected override Task OnMount()
    {
        if (EditorDialogScene.Ticking == "around")
        {
            _ticker = new PumpTicker(() =>
            {
                _ticks++;
                StateHasChanged();
            });
        }

        return Task.CompletedTask;
    }

    protected override Task OnUnmount()
    {
        _ticker?.Dispose();
        return Task.CompletedTask;
    }

    protected override Component? Render() =>
    [
        P.Id("ticks")[_ticks.ToString(CultureInfo.InvariantCulture)],
        Router,
        Ui.ConfirmLeave.Stay("Stay").Leave("Leave")
    ];
}

/// <summary>A list at <c>/drivers</c> whose rows open their editor over it at <c>?edit=</c>, as a flyout.</summary>
[Route("/drivers")]
public sealed partial class EditorDialogListPage : Component
{
    [QueryParam("edit")] public string? Edit { get; set; }

    private static RouteUrl Here => Routes.EditorDialogListPage();

    protected override Component? Render() =>
    [
        P.Id("rows")["r0 r1 r2"],
        Ul[new[] { "r0", "r1", "r2" }.Select(row => Li.Key(row)[Ui.Button.Id("edit-" + row).Href(Here.With("edit", row))[row]])],
        For(Edit, EditorDialogLoad.Key(Edit ?? "closed").Editing(Edit ?? "new").Back(Here), Here)
    ];

    // The apps' own EditorDialog.For, as they wrote it.
    private static Component For(string? editing, Component? content, RouteUrl list) =>
        Ui.Modal.Key("editor").Flyout(true).Open(editing is not null)
            .OnClose(() => { if (editing is not null) Go.To(list).Replacing(); })[
            editing is null ? null : content
        ];
}

/// <summary>The same list with the kit's <c>Ui.EditorDialog</c>, its form naming the record it read.</summary>
[Route("/titled-drivers")]
public sealed partial class EditorDialogTitledListPage : Component
{
    [QueryParam("edit")] public string? Edit { get; set; }

    protected override Component? Render() =>
    [
        Ul[new[] { "r0", "r1", "r2" }.Select(row => Li.Key(row)[Ui.Button.Id("edit-" + row).Href(Routes.EditorDialogTitledListPage().With("edit", row))[row]])],
        Ui.EditorDialog.In("edit").Flyout()[EditorDialogTitledForm.Editing(Edit ?? "new")]
    ];
}

/// <summary>The form's own component, drawing the heading the dialog is named by.</summary>
public sealed partial class EditorDialogTitledForm : Component
{
    public required string Editing { get; set; }

    protected override Component? Render() => [Ui.EditorDialogHeading["Edit " + Editing], P.Id("editing")[Editing]];
}

/// <summary>Reads the record, a moment after it opens, then shows its form.</summary>
public sealed partial class EditorDialogLoad : Component
{
    private EditorDialogRow? _row;

    public string Editing { get; set; } = "new";

    public RouteUrl? Back { get; set; }

    protected override async Task OnMount()
    {
        await Task.Delay(40);
        _row = new EditorDialogRow { Name = Editing };
    }

    protected override Component? Render() =>
        _row is null ? null : EditorDialogForm.Row(_row).Back(Back ?? Routes.EditorDialogListPage());
}

/// <summary>The form: guarded, a list the page draws, and the kit's buttons, whose cancel is a link back to the list.</summary>
public sealed partial class EditorDialogForm : Component
{
    public required EditorDialogRow Row { get; set; }

    public RouteUrl Back { get; set; }

    protected override Component? Render() =>
        Form.Model(Row).OnSubmit(Save).ConfirmLeave("Discard?").Class("space-y-6")[
            Ui.Input.Bind(() => Row.Name).Id("name").Label("Name"),
            Div.Id("kind")[
                Ui.Select.Bind(() => Row.Kind).Label("Kind").Listbox.Placeholder("Any")[
                    Ui.SelectOption.Value("a")["Alpha"],
                    Ui.SelectOption.Value("b")["Beta"]
                ]
            ],
            Ui.FormButtons.Back(Back)
        ];

    private void Save(EditorDialogRow row) => Go.To(Back);
}
