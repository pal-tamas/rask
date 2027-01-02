using Microsoft.Playwright;
using Rask.Core;
using Rask.Core.Routing;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

using Ui = Rask.Old.Ui;

/// <summary>
///     A form with pickers the kit draws, as an app's first picker page writes one — a name with a rule the
///     store answers, a searchable listbox under it, <c>ConfirmLeave</c> around both — in a real browser.
///     One journey: a pick in each family of drawn control is asked about, what only opens, searches or pages a
///     list is not, a taken name is told at save and not before, and a saved pick is not asked about.
/// </summary>
/// <remarks>
///     What is chosen in a drawn control raises no <c>input</c> in the browser: the page hears the press and
///     says so on the form (<c>data-rask-edited</c>), and the guard asks. Every step counts the questions it
///     was asked, because a guard that never asked and one that was answered look the same from the page. Each
///     step after the first loads the form again: a new page on the server, nothing chosen and nothing asked.
/// </remarks>
public sealed class PickerFormJourneyTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private const string Message = "Elhagyja a raktárt mentés nélkül?";

    private const string Edited = "form[data-rask-edited]";

    // How the reader changes the value of each family of drawn control: what opens it, when anything does,
    // and what is then pressed. Ui.Autocomplete is not here: its pick first writes the input through a call
    // into the browser, and that the commit behind it marks the form is ReaderChangesMakeTheFormUnsavedTests'.
    private static readonly (string Family, string? Opens, string Picks)[] Families =
    [
        ("listbox", "[data-ui-select-button]", "[data-ui-option]:visible"),
        ("several", "[data-ui-select-button]", "[data-ui-option]:visible"),
        ("combobox", "input[role=combobox]", "[data-ui-option]:visible"),
        ("pillbox", "[role=combobox]", "[data-ui-listbox-option]:visible"),
        ("calendar", null, "td[data-date]:not([data-outside]) button:not([disabled])"),
        ("date", "[data-ui-date-picker-button]", "td[data-date]:not([data-outside]) button:visible:not([disabled])"),
        ("time", "button", "button[role=option]:visible"),
        ("colour", "[data-ui-color-picker-swatch-button]", "[data-ui-color-picker-swatch]:visible"),
    ];

    // A box narrowed by typing: the box, its input, its options and the trigger that says whether it is open.
    private static readonly (string Box, string Input, string Option, string Trigger)[] Narrowed =
    [
        ("#combobox", "input[role=combobox]", "[data-ui-option]", "input[role=combobox]"),
        ("#pillbox-typed", "input[role=combobox]", "[data-ui-listbox-option]", "[data-ui-pillbox-trigger]"),
    ];

    [Fact]
    public async Task A_guarded_form_of_drawn_pickers_asks_before_leaving_only_when_something_was_chosen()
    {
        await using var session = await HookSession.OpenAsync<PickerFormPage>(playwright, journey: nameof(PickerFormJourneyTests));
        var page = session.Page;
        var asked = Answer(page);
        await session.HooksLoadedAsync();

        for (var i = 0; i < Families.Length; i++)
        {
            var (family, opens, picks) = Families[i];
            var fresh = i > 0;
            await session.StepAsync($"a value chosen in the {family} is asked about before a link takes the reader away", async () =>
            {
                if (fresh)
                {
                    await StartOverAsync(session, asked);
                }

                await ChooseAsync(page, family, opens, picks);
                await page.Keyboard.PressAsync("Escape");
                await page.ClickAsync("#to-list");
                await page.ClickAsync("#count");

                await Expect(page.Locator("#counted")).ToHaveTextAsync("count=1");
                await Expect(page.Locator("#path")).ToHaveTextAsync("path=/");
                Assert.Equal(["confirm:" + Message], asked);
            });
        }

        await session.StepAsync("a form whose lists were only opened lets the reader go without asking", async () =>
        {
            await StartOverAsync(session, asked);

            await page.ClickAsync("#listbox [data-ui-select-button]");
            await Expect(page.Locator("#listbox [data-ui-option]:visible").First).ToBeVisibleAsync();
            await page.Keyboard.PressAsync("Escape");
            await page.ClickAsync("#to-list");

            await Expect(page.Locator("#path")).ToHaveTextAsync("path=/list");
            Assert.Empty(asked);
        });
        await session.StepAsync("text typed into a list's search field is no edit and cancel goes without asking", async () =>
        {
            await StartOverAsync(session, asked);

            await page.ClickAsync("#listbox [data-ui-select-button]");
            await page.Locator("#listbox [data-ui-select-search] input").PressSequentiallyAsync("Ba");
            await Expect(page.Locator("#listbox [data-ui-option]:not([data-hidden])")).ToHaveTextAsync(["Bag"]);
            await page.Keyboard.PressAsync("Escape");
            await page.ClickAsync("#cancel");

            await Expect(page.Locator("#path")).ToHaveTextAsync("path=/list");
            Assert.Empty(asked);
        });
        foreach (var (box, input, option, trigger) in Narrowed)
        {
            await session.StepAsync($"text typed to narrow {box} is no edit either", async () =>
            {
                await StartOverAsync(session, asked);

                var field = page.Locator(box).Locator(input);
                await field.ClickAsync();
                await field.PressSequentiallyAsync("Ba");
                await Expect(page.Locator(box).Locator(option + ":not([data-hidden])")).ToHaveTextAsync(["Bag"]);
                await Expect(page.Locator(box).Locator(trigger)).ToHaveAttributeAsync("aria-expanded", "true");
                await page.Keyboard.PressAsync("Escape");

                // The page has answered Escape once its trigger says shut: the reader's next press comes after that.
                await Expect(page.Locator(box).Locator(trigger)).ToHaveAttributeAsync("aria-expanded", "false");

                // Asked of the guard itself, as a link asks it: true is "go", with no question put to the reader.
                var mayLeave = await page.EvaluateAsync<bool>("() => window.__raskHookSeam.leave(() => {})");

                Assert.True(mayLeave);
                Assert.Empty(asked);
            });
        }

        await session.StepAsync("paging a calendar by its month list is no edit", async () =>
        {
            await StartOverAsync(session, asked);

            await page.Locator("#calendar-lists select").First.SelectOptionAsync("3");
            await Expect(page.Locator("#calendar-lists td[data-date$=\"-03-15\"]")).ToHaveCountAsync(1);
            await page.ClickAsync("#cancel");

            await Expect(page.Locator("#path")).ToHaveTextAsync("path=/list");
            Assert.Empty(asked);
        });
        await session.StepAsync("a taken name is told at save and not while the list under it is opened, searched and picked from", async () =>
        {
            await StartOverAsync(session, asked);
            var message = page.Locator("#name-field [data-ui-error]");

            await page.FillAsync("#name", "Keleti");
            await page.ClickAsync("#listbox [data-ui-select-button]");
            await page.Locator("#listbox [data-ui-select-search] input").PressSequentiallyAsync("Cs");
            await Expect(page.Locator("#listbox [data-ui-option]:not([data-hidden])")).ToHaveTextAsync(["Csomag"]);
            await page.Locator("#listbox [data-ui-option]:not([data-hidden])").ClickAsync();
            await Expect(page.Locator("#listbox [data-ui-select-button]")).ToContainTextAsync("Csomag");
            var beforeSave = await message.TextContentAsync();
            await page.ClickAsync("#save");

            await Expect(message).ToHaveTextAsync(PickerFormPage.Taken);
            await Expect(page.Locator("#saved")).ToHaveTextAsync("saved=");
            Assert.Equal(string.Empty, beforeSave);
        });
        await session.StepAsync("what was typed while a list drew itself still goes ahead of the reader's next action", async () =>
        {
            await StartOverAsync(session, asked);
            var message = page.Locator("#name-field [data-ui-error]");

            await page.FillAsync("#name", "Keleti");
            await page.ClickAsync("#listbox [data-ui-select-button]");
            await Expect(page.Locator("#listbox [data-ui-select-button]")).ToHaveAttributeAsync("aria-expanded", "true");
            await page.Keyboard.PressAsync("Escape");
            await Expect(page.Locator("#listbox [data-ui-select-button]")).ToHaveAttributeAsync("aria-expanded", "false");
            var afterTheList = await message.TextContentAsync();
            await page.ClickAsync("#count");

            await Expect(page.Locator("#counted")).ToHaveTextAsync("count=1");
            await Expect(message).ToHaveTextAsync(PickerFormPage.Taken);
            Assert.Equal(string.Empty, afterTheList);
        });
        await session.StepAsync("a pick that was saved is not asked about and one made after the save is", async () =>
        {
            await StartOverAsync(session, asked);

            await ChooseAsync(page, "listbox", "[data-ui-select-button]", "[data-ui-option]:visible");
            await page.ClickAsync("#save");
            await Expect(page.Locator("#saved")).ToHaveTextAsync("saved=|Csomag");
            await Expect(page.Locator(Edited)).ToHaveCountAsync(0);
            await page.ClickAsync("#to-list");
            await Expect(page.Locator("#path")).ToHaveTextAsync("path=/list");
            var askedAfterTheSave = asked.Count;
            await page.ClickAsync("#to-form");
            await ChooseAsync(page, "calendar", null, "td[data-date]:not([data-outside]) button:not([disabled])");
            await page.ClickAsync("#to-list");
            await page.ClickAsync("#count");

            await Expect(page.Locator("#counted")).ToHaveTextAsync("count=1");
            await Expect(page.Locator("#path")).ToHaveTextAsync("path=/");
            Assert.Equal(0, askedAfterTheSave);
            Assert.Equal(["confirm:" + Message], asked);
        });
    }

    // A fresh form for the next step: a new load is a new page on the server, with nothing chosen, nothing counted
    // and nothing asked yet.
    private static async Task StartOverAsync(HookSession session, List<string> asked)
    {
        await session.Page.GotoAsync(session.BaseUrl + "/");
        await session.HooksLoadedAsync();
        asked.Clear();
    }

    // The page has heard the press once the form says so: that is what the guard reads, and what a reader's
    // next press — a human's — comes after.
    private static async Task ChooseAsync(IPage page, string family, string? opens, string picks)
    {
        var control = page.Locator("#" + family);
        if (opens is not null)
        {
            await control.Locator(opens).First.ClickAsync();
        }

        await control.Locator(picks).First.ClickAsync();
        await Expect(control.Locator("[aria-selected=true], [data-selected], [aria-checked=true], [aria-pressed=true]").First).ToBeAttachedAsync();
        // The colour picker, the calendars, a bound select and a bound pillbox are the browser's: a pick is an
        // `input` on their field, which the form counts as it counts typing, and the page hears of it only with the
        // next action. Every other family is drawn by the page, which marks the form.
        if (family is not ("colour" or "calendar" or "date" or "listbox" or "several" or "combobox" or "pillbox" or "pillbox-typed"))
        {
            await Expect(page.Locator(Edited)).ToHaveCountAsync(1);
        }
    }

    // The guard's question is answered "stay" and written down. The browser's own question as the next step loads
    // the form again over an edited one (beforeunload) is answered "leave" and is not the guard's: it is not counted.
    private static List<string> Answer(IPage page)
    {
        List<string> asked = [];
        page.Dialog += (_, dialog) =>
        {
            if (string.Equals(dialog.Type, "beforeunload", StringComparison.Ordinal))
            {
                _ = dialog.AcceptAsync();
                return;
            }

            asked.Add(dialog.Type + ":" + dialog.Message);
            _ = dialog.DismissAsync();
        };
        return asked;
    }
}

internal sealed class YardDraft
{
    public string Name { get; set; } = "";

    public string? Package { get; set; }

    public List<string> Packages { get; set; } = [];

    public string? Kind { get; set; }

    public List<string> Tags { get; set; } = [];

    public string City { get; set; } = "";

    public DateOnly? Day { get; set; }

    public List<string> Labels { get; set; } = [];

    public DateOnly? Checked { get; set; }

    public DateOnly? From { get; set; }

    public TimeOnly? At { get; set; }

    public string Colour { get; set; } = "";
}

/// <summary>A guarded form of drawn pickers at <c>/</c>, each in a box named after its family, and a path to leave it for.</summary>
public sealed partial class PickerFormPage(RouteState route) : Component
{
    internal const string Taken = "Ilyen néven már létezik raktár.";

    private static readonly string[] Packages = ["Csomag", "Doboz", "Bag"];

    private readonly YardDraft _yard = new();
    private string _saved = "";
    private int _count;

    protected override Component? HeadAssets => Markup.Title["picker form"];

    protected override string? HtmlLang => "hu";

    protected override Component? Render() =>
    [
        P.Id("path")[$"path={route.Path}"],
        P.Id("saved")[$"saved={_saved}"],
        P.Id("counted")[$"count={_count}"],
        Button.Id("count").OnClick(() => _count++)["count"],
        NavLink.Href("/").Id("to-form")["form"],
        NavLink.Href("/list").Id("to-list")["list"],
        string.Equals(route.Path, "/", StringComparison.Ordinal) ? YardForm() : null
    ];

    private Component YardForm() =>
        Form.Model(_yard).OnSubmit(Save).ConfirmLeave("Elhagyja a raktárt mentés nélkül?")[
            Div.Id("name-field")[
                Ui.Field[
                    Ui.Label["Megnevezés"],
                    Ui.Input.Bind(() => _yard.Name).Id("name").Validate(name => name == "Keleti" ? [Taken] : []),
                    Ui.Error
                ]
            ],
            Div.Id("listbox")[Ui.Select.Bind(() => _yard.Package).Listbox.Searchable().Placeholder("Válasszon…")[Options()]],
            Div.Id("several")[Ui.Select.Bind(() => _yard.Packages).Listbox.Multiple().Placeholder("Válasszon…")[Options()]],
            Div.Id("combobox")[Ui.Select.Bind(() => _yard.Kind).Combobox.Placeholder("Válasszon…")[Options()]],
            Div.Id("pillbox")[Ui.Pillbox.Bind(() => _yard.Tags).Placeholder("Válasszon…")[Packages.Select(package => Ui.PillboxOption.Key(package)[package])]],
            Div.Id("pillbox-typed")[Ui.Pillbox.Bind(() => _yard.Labels).Combobox.Placeholder("Válasszon…")[Packages.Select(package => Ui.PillboxOption.Key(package)[package])]],
            Div.Id("calendar-lists")[Ui.Calendar.Bind(() => _yard.Checked).SelectableHeader()],
            Div.Id("autocomplete")[Ui.Autocomplete.Bind(() => _yard.City)[Packages.Select(package => Ui.AutocompleteItem.Key(package)[package])]],
            Div.Id("calendar")[Ui.Calendar.Bind(() => _yard.Day)],
            Div.Id("date")[Ui.DatePicker.Bind(() => _yard.From).Type(Ui.DatePickerType.Button)],
            Div.Id("time")[Ui.TimePicker.Bind(() => _yard.At)],
            Div.Id("colour")[Ui.ColorPicker.Bind(() => _yard.Colour)],
            NavLink.Href("/list").Id("cancel")["Mégse"],
            Ui.Button.Primary.Submit.Id("save")["Mentés"]
        ];

    private static IEnumerable<Component> Options() => Packages.Select(package => Ui.SelectOption.Key(package).Value(package)[package]);

    private void Save() => _saved = $"{_yard.Name}|{_yard.Package}";
}
