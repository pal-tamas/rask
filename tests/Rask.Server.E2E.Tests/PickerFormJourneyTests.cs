using Microsoft.Playwright;
using Rask.Core;
using Rask.Core.Routing;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>
///     A form with pickers the kit draws, as an app's first picker page writes one — a name with a rule the
///     store answers, a select and a searched combobox under it, <c>ConfirmLeave</c> around both — in a real browser.
///     One journey: a pick in each family of drawn control is asked about, what only opens, searches or pages a
///     list is not, a taken name is told at save and not before, and a saved pick is not asked about.
/// </summary>
/// <remarks>
///     What is chosen in a list raises no <c>input</c> in the browser: the page hears the press and says so on the
///     form (<c>data-rask-edited</c>), and the guard asks. Every step counts the questions it
///     was asked, because a guard that never asked and one that was answered look the same from the page. Each
///     step after the first loads the form again: a new page on the server, nothing chosen and nothing asked.
/// </remarks>
public sealed class PickerFormJourneyTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private const string Message = "Elhagyja a raktárt mentés nélkül?";

    private const string Edited = "form[data-rask-edited]";

    private const string Row = "[role=option]:visible:not([data-hidden])";

    private const string Day = "td[data-date]:not([data-outside]) button:visible";

    private const string Searched = "#combobox input[role=combobox]";

    // How the reader changes the value of each family of drawn control: what opens it, when anything does,
    // and what is then pressed.
    private static readonly (string Family, string? Opens, string Picks)[] Families =
    [
        ("select", "[data-slot=select-trigger]", Row),
        ("several", "[data-slot=select-trigger]", Row),
        ("combobox", "input[role=combobox]", Row),
        ("chips", "input[role=combobox]", Row),
        ("radio", null, "input[type=radio]"),
        ("toggle", null, "button"),
        ("calendar", null, Day),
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

            await page.ClickAsync("#select [data-slot=select-trigger]");
            await Expect(page.Locator("#select " + Row).First).ToBeVisibleAsync();
            await page.Keyboard.PressAsync("Escape");
            await page.ClickAsync("#to-list");

            await Expect(page.Locator("#path")).ToHaveTextAsync("path=/list");
            Assert.Empty(asked);
        });
        foreach (var box in new[] { "#combobox", "#chips" })
        {
            await session.StepAsync($"text typed to narrow {box} is no edit, and cancel goes without asking", async () =>
            {
                await StartOverAsync(session, asked);

                var field = page.Locator(box + " input[role=combobox]");
                await field.ClickAsync();
                await field.PressSequentiallyAsync("Ba");
                await Expect(page.Locator(box + " " + Row)).ToHaveTextAsync(["Bag"]);
                await page.Keyboard.PressAsync("Escape");
                await Expect(field).ToHaveAttributeAsync("aria-expanded", "false");

                // Asked of the guard itself, as a link asks it: true is "go", with no question put to the reader.
                var mayLeave = await page.EvaluateAsync<bool>("() => window.__raskHookSeam.leave(() => {})");
                await page.ClickAsync("#cancel");

                Assert.True(mayLeave);
                await Expect(page.Locator("#path")).ToHaveTextAsync("path=/list");
                Assert.Empty(asked);
            });
        }

        await session.StepAsync("paging a calendar by its month list is no edit", async () =>
        {
            await StartOverAsync(session, asked);

            await page.Locator("#calendar select").First.SelectOptionAsync(new SelectOptionValue { Index = 2 });
            await Expect(page.Locator("#calendar select").First).ToHaveJSPropertyAsync("selectedIndex", 2);
            await page.ClickAsync("#cancel");

            await Expect(page.Locator("#path")).ToHaveTextAsync("path=/list");
            Assert.Empty(asked);
        });
        await session.StepAsync("a taken name is told at save and not while the list under it is opened and searched", async () =>
        {
            await StartOverAsync(session, asked);
            var message = page.Locator("#name-field [data-slot=field-error]");

            await page.FillAsync("#name", "Keleti");
            await page.ClickAsync(Searched);
            await page.Locator(Searched).PressSequentiallyAsync("Cs");
            await Expect(page.Locator("#combobox " + Row)).ToHaveTextAsync(["Csomag"]);
            var beforeThePick = await message.CountAsync();
            await page.ClickAsync("#combobox " + Row);
            await Expect(page.Locator(Searched)).ToHaveValueAsync("Csomag");
            await page.ClickAsync("#save");

            await Expect(message).ToHaveTextAsync(PickerFormPage.Taken);
            await Expect(page.Locator("#saved")).ToHaveTextAsync("saved=");
            Assert.Equal(0, beforeThePick);
        });
        await session.StepAsync("what was typed while a list drew itself still goes ahead of the reader's next action", async () =>
        {
            await StartOverAsync(session, asked);
            var message = page.Locator("#name-field [data-slot=field-error]");
            var trigger = page.Locator("#select [data-slot=select-trigger]");

            await page.FillAsync("#name", "Keleti");
            await trigger.ClickAsync();
            await Expect(trigger).ToHaveAttributeAsync("aria-expanded", "true");
            await page.Keyboard.PressAsync("Escape");
            await Expect(trigger).ToHaveAttributeAsync("aria-expanded", "false");
            var afterTheList = await message.CountAsync();
            await page.ClickAsync("#count");

            await Expect(page.Locator("#counted")).ToHaveTextAsync("count=1");
            await Expect(message).ToHaveTextAsync(PickerFormPage.Taken);
            Assert.Equal(0, afterTheList);
        });
        await session.StepAsync("a pick that was saved is not asked about and one made after the save is", async () =>
        {
            await StartOverAsync(session, asked);

            await ChooseAsync(page, "select", "[data-slot=select-trigger]", Row);
            await page.ClickAsync("#save");
            await Expect(page.Locator("#saved")).ToHaveTextAsync("saved=|Csomag");
            await Expect(page.Locator(Edited)).ToHaveCountAsync(0);
            await page.ClickAsync("#to-list");
            await Expect(page.Locator("#path")).ToHaveTextAsync("path=/list");
            var askedAfterTheSave = asked.Count;
            await page.ClickAsync("#to-form");
            await ChooseAsync(page, "calendar", null, Day);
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
        await Expect(page.Locator(Edited)).ToHaveCountAsync(1);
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

    public string Plan { get; set; } = "";

    public bool Pinned { get; set; }

    public DateOnly? Day { get; set; }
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
                    Ui.FieldLabel["Megnevezés"],
                    Ui.Input.Bind(() => _yard.Name).Id("name").Validate(name => name == "Keleti" ? [Taken] : [])
                ]
            ],
            Div.Id("select")[Ui.Select.Bind(() => _yard.Package)[Trigger(), Rows()]],
            Div.Id("several")[Ui.Select.Bind(() => _yard.Packages)[Trigger(), Rows()]],
            Div.Id("combobox")[Ui.Combobox.Bind(() => _yard.Kind).Items(Packages)],
            Div.Id("chips")[Ui.Combobox.Bind(() => _yard.Tags).Items(Packages)],
            Div.Id("radio")[Ui.RadioGroup.Bind(() => _yard.Plan)[Ui.RadioGroupItem.Value("day"), Ui.RadioGroupItem.Value("night")]],
            Div.Id("toggle")[Ui.Toggle.Bind(() => _yard.Pinned)["Kitűzve"]],
            Div.Id("calendar")[Ui.Calendar.Bind(() => _yard.Day).Dropdown(true)],
            NavLink.Href("/list").Id("cancel")["Mégse"],
            Ui.Button.Submit.Id("save")["Mentés"]
        ];

    private static Component Trigger() => Ui.SelectTrigger[Ui.SelectValue.Placeholder("Válasszon…")];

    private static Component Rows() => Ui.SelectContent[Packages.Select(package => Ui.SelectItem.Key(package).Value(package)[package])];

    private void Save() => _saved = $"{_yard.Name}|{_yard.Package}";
}
