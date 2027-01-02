using Microsoft.Playwright;
using Rask.Core;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using Rask.Values;
using Rask.Wire;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>
///     A submit the page refused takes the reader to what is wrong, on a live server page: focus moves to the first
///     invalid field and it is scrolled into view — for the form's rules, for a save that refused with a field
///     failure, inside a modal, on a tab that is not the one shown, and for the kit's own controls. A reader who
///     moved on while the submit was in flight is left where they went.
/// </summary>
/// <remarks>
///     Two journeys over the one page of refusing forms: on a desktop — the rules, Enter, a correction, a field
///     failure, the tabs, a slow save left, the kit's controls, a slow save waited for (on the page loaded again), a
///     modal; and on a phone — the rules, a field failure, the tabs and a modal. Which fields a refusal marks invalid
///     is <c>FormRefusedMarkTests</c>' (Rask.Core.Tests). The runtime half is <c>rask-first-invalid.ts</c> (FirstInvalidTests on Jint); the WASM
///     host's is the site's form-tabs journey.
/// </remarks>
public sealed class FirstInvalidFieldTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    // The id of what has focus, whether it is on screen, and whether it is (or is inside) a field marked invalid.
    private const string FocusState =
        """
        () => {
            const a = document.activeElement;
            const r = a.getBoundingClientRect();
            return [
                a.id || a.tagName,
                r.bottom > 0 && r.top < innerHeight && r.right > 0 && r.left < innerWidth,
                !!a.closest('[aria-invalid="true"]') || !!a.querySelector('[aria-invalid="true"]'),
                a.closest('form') ? a.closest('form').id : ''
            ].join('|');
        }
        """;

    private sealed record Focus(string Id, bool OnScreen, bool Invalid, string Form)
    {
        public static Focus Read(string said)
        {
            var parts = said.Split('|');
            return new Focus(parts[0], parts[1] == "true", parts[2] == "true", parts[3]);
        }
    }

    private Task<HookSession> OpenAsync(int width, int height, string journey) =>
        HookSession.OpenAsync<FirstInvalidPage>(
            playwright, new() { ViewportSize = new() { Width = width, Height = height } }, journey: journey);

    // Read once the scroll that brings it into view has settled — smooth, for a reader who did not ask for less
    // motion — or after five seconds, when what is read says it is not on screen.
    private static async Task<Focus> FocusedAsync(IPage page)
    {
        try
        {
            await page.WaitForFunctionAsync(
                "() => { const r = document.activeElement.getBoundingClientRect(); return r.bottom > 0 && r.top < innerHeight && r.right > 0 && r.left < innerWidth; }",
                null,
                new() { Timeout = 5_000 });
        }
        catch (TimeoutException)
        {
            // Read below, and reported as off screen.
        }

        return Focus.Read(await page.EvaluateAsync<string>(FocusState));
    }

    [Fact]
    public async Task On_a_desktop_every_kind_of_refusal_takes_the_reader_to_the_field_it_is_about()
    {
        await using var session = await OpenAsync(1280, 800, nameof(FirstInvalidFieldTests) + "-desktop");
        var page = session.Page;

        await RulesStepAsync(session);
        await session.StepAsync("a submit pressed with Enter in a field focuses the first invalid one", async () =>
        {
            await page.FocusAsync("#rules-name");
            await page.Keyboard.PressAsync("Enter");

            await Expect(page.Locator("#rules-email")).ToBeFocusedAsync();
        });
        await session.StepAsync("a corrected field hands the next refusal to the field still wrong and an accepted save moves nothing", async () =>
        {
            await page.ClickAsync("#rules-save");
            await Expect(page.Locator("#rules-email")).ToBeFocusedAsync();
            await page.FillAsync("#rules-email", "ada@example.com");

            await page.ClickAsync("#rules-save");
            await Expect(page.Locator("#rules-city")).ToBeFocusedAsync();
            await page.FillAsync("#rules-city", "Oslo");
            await page.ClickAsync("#rules-save");

            await Expect(page.Locator("#rules-said")).ToHaveTextAsync("saved Ada, Oslo");
            Assert.Equal("rules-save", await session.FocusAsync());
        });
        await StoreStepAsync(session);
        await TabsStepAsync(session);
        await session.StepAsync("a reader who moves to another field while the save is in flight is left there", async () =>
        {
            await page.ClickAsync("#slow-save");
            await page.ClickAsync("#elsewhere");
            await Expect(page.Locator("#slow-code")).ToHaveAttributeAsync("aria-invalid", "true", new() { Timeout = 10_000 });
            await page.Keyboard.TypeAsync("note");

            Assert.Equal("elsewhere", await session.FocusAsync());
            await Expect(page.Locator("#elsewhere")).ToHaveValueAsync("note");
        });
        foreach (var control in new[] { "select", "date", "chips" })
        {
            await session.StepAsync($"a kit {control} that is the first invalid field takes focus where the keyboard works it", async () =>
            {
                await page.ClickAsync($"#{control}-save");
                await page.WaitForFunctionAsync(
                    "f => document.activeElement.closest('form') === document.getElementById(f) && document.activeElement.id !== f + '-save'",
                    control);
                var focus = await FocusedAsync(page);

                Assert.True(focus.Invalid, $"focus went to {focus.Id}, which is no part of the invalid {control}");
                Assert.True(focus.OnScreen, $"the {control} was focused off screen");
                Assert.Equal(control, focus.Form);
            });
        }

        await session.StepAsync("a reader who waits for a slow save is taken to the field it refused", async () =>
        {
            // A page the slow save has not refused yet: the field the step waits for is not marked already.
            await page.GotoAsync(session.BaseUrl + "/");

            await page.ClickAsync("#slow-save");

            await Expect(page.Locator("#slow-code")).ToBeFocusedAsync(new() { Timeout = 10_000 });
        });
        // Last: the modal stays open over everything else on the page.
        await ModalStepAsync(session);
    }

    [Fact]
    public async Task On_a_phone_a_refusal_takes_the_reader_to_the_field_it_is_about()
    {
        await using var session = await OpenAsync(390, 844, nameof(FirstInvalidFieldTests) + "-phone");

        await RulesStepAsync(session);
        await StoreStepAsync(session);
        await TabsStepAsync(session);
        await ModalStepAsync(session);
    }

    private static Task RulesStepAsync(HookSession session) =>
        session.StepAsync("a submit the rules refuse focuses the first invalid field and scrolls it into view", async () =>
        {
            var page = session.Page;

            await page.ClickAsync("#rules-save");
            await Expect(page.Locator("#rules-email")).ToBeFocusedAsync();
            var focus = await FocusedAsync(page);

            Assert.Equal(new Focus("rules-email", true, true, "rules"), focus);
        });

    private static Task StoreStepAsync(HookSession session) =>
        session.StepAsync("a save that refuses with a field failure focuses the field it names", async () =>
        {
            var page = session.Page;

            await page.ClickAsync("#store-save");
            await Expect(page.Locator("#store-number")).ToBeFocusedAsync();
            var focus = await FocusedAsync(page);

            Assert.Equal(new Focus("store-number", true, true, "store"), focus);
        });

    private static Task TabsStepAsync(HookSession session) =>
        session.StepAsync("a refused save opens the tab holding the first invalid field and focuses it once shown", async () =>
        {
            var page = session.Page;
            var tabs = page.Locator("#tabs");
            await tabs.GetByRole(Microsoft.Playwright.AriaRole.Tab, new() { Name = "Notes" }).ClickAsync();

            await page.ClickAsync("#tabs-save");
            await Expect(page.Locator("#tabs-email")).ToBeFocusedAsync();
            var first = await FocusedAsync(page);
            await page.Keyboard.TypeAsync("ops@example.com");
            await page.ClickAsync("#tabs-save");
            await Expect(page.Locator("#tabs-street")).ToBeFocusedAsync();
            var second = await FocusedAsync(page);

            Assert.Equal(new Focus("tabs-email", true, true, "tabs"), first);
            Assert.Equal(new Focus("tabs-street", true, true, "tabs"), second);
            await Expect(tabs.GetByRole(Microsoft.Playwright.AriaRole.Tab, new() { Name = "Address" })).ToHaveAttributeAsync("aria-selected", "true");
        });

    private static Task ModalStepAsync(HookSession session) =>
        session.StepAsync("a save refused inside a modal focuses the field in the modal and leaves it open", async () =>
        {
            var page = session.Page;
            await page.ClickAsync("#rename");
            await Expect(page.Locator("dialog[data-rask-modal]")).ToBeVisibleAsync();
            await page.FillAsync("#modal-name", "Budapest");

            await page.ClickAsync("#modal-save");
            await Expect(page.Locator("#modal-note")).ToBeFocusedAsync();
            var focus = await FocusedAsync(page);

            Assert.Equal(new Focus("modal-note", true, true, "modal"), focus);
            Assert.True(await page.Locator("dialog[data-rask-modal]").EvaluateAsync<bool>("d => d.matches(':modal')"), "the refused save closed the modal");
        });
}

/// <summary>Forms that refuse: by their rules, by their save, slowly, in a modal, on tabs, and on kit controls.</summary>
public sealed partial class FirstInvalidPage : Component
{
    private readonly Contact _contact = new();
    private readonly Invoice _invoice = new();
    private readonly Invoice _slow = new();
    private readonly Renaming _renaming = new();
    private readonly Supplier _supplier = new();
    private readonly RoomChoice _room = new();
    private readonly DayChoice _day = new();
    private readonly TagChoice _tags = new();
    private string _said = "";
    private bool _open;

    protected override Component? HeadAssets => Markup.Title["first invalid"];

    protected override string? HtmlLang => "en";

    protected override Component? Render() =>
    [
        P.Id("rules-said")[_said],
        Input.Value(string.Empty).Id("elsewhere"),
        Form.Model(_contact).OnSubmit(c => _said = $"saved {c.Name}, {c.City}").Id("rules")[
            Ui.Field[Ui.FieldLabel["Name"], Ui.Input.Bind(() => _contact.Name).Id("rules-name")],
            // Far enough down that the field the refusal names has to be scrolled to.
            Div.Style("height:1400px"),
            Ui.Field[Ui.FieldLabel["Email"], Ui.Input.Bind(() => _contact.Email).Id("rules-email")],
            Ui.Field[Ui.FieldLabel["City"], Ui.Input.Bind(() => _contact.City).Id("rules-city")],
            Div.Style("height:1400px"),
            Ui.Button.Submit.Id("rules-save")["Save"]
        ],
        Form.Model(_invoice).OnSubmit(Store).Id("store")[
            Ui.Field[Ui.FieldLabel["Year"], Ui.Input.Bind(() => _invoice.Year).Id("store-year")],
            Ui.Field[Ui.FieldLabel["Number"], Ui.Input.Bind(() => _invoice.Number).Id("store-number")],
            Ui.Button.Submit.Id("store-save")["Save"]
        ],
        Form.Model(_slow).OnSubmit(StoreSlowly).Id("slow")[
            Ui.Field[Ui.FieldLabel["Year"], Ui.Input.Bind(() => _slow.Year).Id("slow-year")],
            Ui.Field[Ui.FieldLabel["Code"], Ui.Input.Bind(() => _slow.Number).Id("slow-code")],
            Ui.Button.Submit.Id("slow-save")["Save"]
        ],
        Button.Id("rename").OnClick(() => _open = true)["rename"],
        Ui.Dialog.Open(_open).OnClose(() => _open = false)[
            Form.Model(_renaming).OnSubmit(Rename).Id("modal")[
                Ui.Field[Ui.FieldLabel["Name"], Ui.Input.Bind(() => _renaming.Name).Id("modal-name")],
                Ui.Field[Ui.FieldLabel["Note"], Ui.Input.Bind(() => _renaming.Note).Id("modal-note")],
                Ui.Button.Submit.Id("modal-save")["Rename"]
            ]
        ],
        Form.Model(_supplier).OnSubmit(_ => { }).Id("tabs")[
            Ui.Tabs.Value("details")[
                Ui.TabsList[Ui.TabsTrigger.Value("details")["Details"], Ui.TabsTrigger.Value("address")["Address"], Ui.TabsTrigger.Value("notes")["Notes"]],
                Ui.TabsContent.Value("details")[
                    Ui.Field[Ui.FieldLabel["Name"], Ui.Input.Bind(() => _supplier.Name).Id("tabs-name")],
                    Ui.Field[Ui.FieldLabel["Email"], Ui.Input.Bind(() => _supplier.Email).Id("tabs-email")]],
                Ui.TabsContent.Value("address")[Ui.Field[Ui.FieldLabel["Street"], Ui.Input.Bind(() => _supplier.Street).Id("tabs-street")]],
                Ui.TabsContent.Value("notes")[Ui.Field[Ui.FieldLabel["Notes"], Ui.Textarea.Bind(() => _supplier.Notes).Id("tabs-notes")]]],
            Ui.Button.Submit.Id("tabs-save")["Save"]
        ],
        Form.Model(_room).OnSubmit(_ => { }).Id("select")[
            Ui.Field[Ui.FieldLabel["Room"], Ui.Select.Bind(() => _room.Room)[
                Ui.SelectTrigger[Ui.SelectValue.Placeholder("Choose…")],
                Ui.SelectContent[Ui.SelectItem.Value("attic")["Attic"], Ui.SelectItem.Value("cellar")["Cellar"]]]],
            Ui.Button.Submit.Id("select-save")["Save"]
        ],
        Form.Model(_day).OnSubmit(_ => { }).Id("date")[
            Ui.Field.Bind(() => _day.Day),
            Ui.Button.Submit.Id("date-save")["Save"]
        ],
        Form.Model(_tags).OnSubmit(_ => { }).Id("chips")[
            Ui.Field[Ui.FieldLabel["Tags"], Ui.Combobox.Bind(() => _tags.Tags).Items(["Alpha", "Beta"])],
            Ui.Button.Submit.Id("chips-save")["Save"]
        ]
    ];

    private static void Store(Invoice invoice) =>
        throw new FieldsSaid(new FieldFailure("That number is taken.", ["Number"]));

    private static async Task StoreSlowly(Invoice invoice)
    {
        await Task.Delay(TimeSpan.FromMilliseconds(800));
        throw new FieldsSaid(new FieldFailure("That code is taken.", ["Number"]));
    }

    private void Rename(Renaming renaming)
    {
        if (string.Equals(renaming.Name, "Budapest", StringComparison.Ordinal))
        {
            throw new FieldsSaid(new FieldFailure("Say why it is renamed.", ["Note"]));
        }

        _open = false;
    }

    // The forms' own rules: each field must be filled.
    private sealed class Contact : IRules
    {
        public string Name { get; set; } = "Ada";

        public string Email { get; set; } = "";

        public string City { get; set; } = "";

        public async IAsyncEnumerable<Problem> Rules()
        {
            if (string.IsNullOrWhiteSpace(Name))
            {
                yield return Problem.At(Name, Rask.Rules.Required);
            }

            if (string.IsNullOrWhiteSpace(Email))
            {
                yield return Problem.At(Email, Rask.Rules.Required);
            }

            if (string.IsNullOrWhiteSpace(City))
            {
                yield return Problem.At(City, Rask.Rules.Required);
            }
        }
    }

    private sealed class Invoice
    {
        public string Year { get; set; } = "2026";

        public string Number { get; set; } = "42";
    }

    private sealed class Renaming
    {
        public string Name { get; set; } = "";

        public string Note { get; set; } = "";
    }

    private sealed class Supplier : IRules
    {
        public string Name { get; set; } = "Aminoff Freight";

        public string Email { get; set; } = "";

        public string Street { get; set; } = "";

        public string Notes { get; set; } = "";

        public async IAsyncEnumerable<Problem> Rules()
        {
            if (string.IsNullOrWhiteSpace(Name))
            {
                yield return Problem.At(Name, Rask.Rules.Required);
            }

            if (string.IsNullOrWhiteSpace(Email))
            {
                yield return Problem.At(Email, Rask.Rules.Required);
            }

            if (string.IsNullOrWhiteSpace(Street))
            {
                yield return Problem.At(Street, Rask.Rules.Required);
            }
        }
    }

    private sealed class RoomChoice : IRules
    {
        public string? Room { get; set; }

        public async IAsyncEnumerable<Problem> Rules()
        {
            if (Room is null)
            {
                yield return Problem.At(Room, Rask.Rules.Required);
            }
        }
    }

    private sealed class DayChoice
    {
        // Required by its type: a day held without `?`.
        public DateOnly Day { get; set; }
    }

    private sealed class TagChoice : IRules
    {
        public List<string> Tags { get; set; } = [];

        public async IAsyncEnumerable<Problem> Rules()
        {
            if (Tags.Count == 0)
            {
                yield return Problem.At(Tags, Rask.Rules.Required);
            }
        }
    }

    private sealed class FieldsSaid(params FieldFailure[] failures) : Exception("refused"), IFieldFailures
    {
        public IReadOnlyList<FieldFailure> Failures => failures;
    }
}
