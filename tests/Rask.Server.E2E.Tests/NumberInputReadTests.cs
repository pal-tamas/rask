using Microsoft.Playwright;
using Rask.Core;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using Rask.Values;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>
///     Text a bound number, date or time input cannot hold, in a real browser over the real socket: the page
///     says under the field what it could not read, nothing is saved, and the first key of a correction takes
///     the sentence away.
/// </summary>
/// <remarks>
///     The browser would refuse these submits itself, with a bubble in its own language, and reports a number
///     field holding a lone minus as empty. Two journeys: a Hungarian reader's fraction and its correction; and,
///     in English, text each kind of input holds back from the page, Enter, a live and a blur-bound field, and a
///     required field beside one. Which sentence the server says for which text, and that the field is marked
///     invalid, is <c>UnreadValueTests</c>' (Rask.Core.Tests).
///     The session fails any journey whose page raised an error nothing caught.
/// </remarks>
public sealed class NumberInputReadTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private const string Whole = "Enter a whole number.";
    private const string Number = "Enter a number.";
    private const string Date = "Enter a valid date.";
    private const string Time = "Enter a valid time.";
    private const string Untouched = "weight= count=0 price= ratio=0 day= at= when= live= blur=";

    // Typed a key at a time over whatever the field held: `fill` refuses text a number input cannot read.
    private static async Task TypeAsync(IPage page, string field, string text)
    {
        var input = page.Locator("#" + field);
        await input.FocusAsync();
        if (!string.IsNullOrEmpty(await input.InputValueAsync()))
        {
            await page.Keyboard.PressAsync("ControlOrMeta+a");
        }

        await input.PressSequentiallyAsync(text);
    }

    // The page loaded again on the same host, for a step that needs an untouched form.
    private static Task FreshAsync(HookSession session) => session.Page.GotoAsync(session.BaseUrl + "/");

    [Fact]
    public async Task A_fraction_in_a_whole_number_field_is_told_in_hungarian_and_goes_at_the_first_key_of_the_correction()
    {
        await using var session = await HookSession.OpenAsync<NumberReadPage>(
            playwright, new() { Locale = "hu-HU", ViewportSize = new() { Width = 1000, Height = 700 } },
            cultures: o => o.SupportedCultures.Add(Culture.Hu), journey: nameof(NumberInputReadTests) + "-hu");
        var page = session.Page;

        await session.StepAsync("a fraction is told in Hungarian, goes at the first key of the correction, and the correction saves", async () =>
        {
            await TypeAsync(page, "weight", "1.5");
            await page.ClickAsync("#save");
            await Expect(page.Locator("#weight-error")).ToHaveTextAsync("Egész számot adjon meg.");
            await Expect(page.Locator("#weight")).ToHaveValueAsync("1.5");
            var savedWhileUnread = await page.Locator("#saved").TextContentAsync();
            await page.Locator("#weight").PressAsync("Backspace");
            await Expect(page.Locator("#weight-error")).ToBeHiddenAsync();
            await page.Locator("#weight").PressAsync("Backspace");
            await page.Locator("#weight").PressSequentiallyAsync("2");
            await page.ClickAsync("#save");

            await Expect(page.Locator("#saved")).ToContainTextAsync("saved=weight=12 ");
            await Expect(page.Locator("#weight")).Not.ToHaveAttributeAsync("aria-invalid", "true");
            Assert.Equal("saved=", savedWhileUnread);
        });
    }

    [Fact]
    public async Task Text_each_kind_of_input_cannot_hold_is_said_under_it_and_saves_nothing()
    {
        await using var session = await HookSession.OpenAsync<NumberReadPage>(playwright, journey: nameof(NumberInputReadTests));
        var page = session.Page;

        // Text the browser holds back from the page — a number input's lone minus and a number past a double, a
        // date, a date and time and a time left half typed — each kind of input once.
        (string Field, string Typed, string Sentence)[] heldBack =
        [
            ("weight", "-", Whole), ("weight", "1e400", Whole), ("day", "12", Date), ("when", "12", Date), ("at", "1", Time),
        ];
        foreach (var (field, typed, sentence) in heldBack)
        {
            await session.StepAsync($"Save over \"{typed}\" in {field} says so under it and saves nothing", async () =>
            {
                await FreshAsync(session);
                await TypeAsync(page, field, typed);
                await page.ClickAsync("#save");

                await Expect(page.Locator("#" + field + "-error")).ToHaveTextAsync(sentence);
                await Expect(page.Locator("#saved")).ToHaveTextAsync("saved=");
                await Expect(page.Locator("#model")).ToHaveTextAsync(Untouched);
            });
        }

        await session.StepAsync("Enter in the field says it as Save does, and a number written with an exponent is read", async () =>
        {
            await FreshAsync(session);
            await TypeAsync(page, "weight", "1.5");
            await page.Keyboard.PressAsync("Enter");
            await Expect(page.Locator("#weight-error")).ToHaveTextAsync(Whole);
            await TypeAsync(page, "weight", "1e3");
            await page.Keyboard.PressAsync("Enter");

            await Expect(page.Locator("#saved")).ToContainTextAsync("saved=weight=1000 ");
            await Expect(page.Locator("#weight-error")).ToBeHiddenAsync();
        });
        foreach (var field in new[] { "live", "blur" })
        {
            await session.StepAsync($"a lone minus in the {field} field is said as the field sends, at its pause or as it is left", async () =>
            {
                await FreshAsync(session);
                await TypeAsync(page, field, "-");
                await page.Keyboard.PressAsync("Tab");

                await Expect(page.Locator("#" + field + "-error")).ToHaveTextAsync(Whole);
                await Expect(page.Locator("#model")).ToHaveTextAsync(Untouched);
            });
        }

        await session.StepAsync("a required field left empty still says required and what was typed elsewhere is kept", async () =>
        {
            await FreshAsync(session);
            await TypeAsync(page, "price", "-");
            await page.ClickAsync("#save");

            await Expect(page.Locator("#weight-error")).ToHaveTextAsync("This field is required.");
            await Expect(page.Locator("#price-error")).ToHaveTextAsync(Number);
            await Expect(page.Locator("#saved")).ToHaveTextAsync("saved=");
        });
    }
}

/// <summary>A form of every kind of field a number, a date or a time is typed into.</summary>
public sealed partial class NumberReadPage : Component
{
    private readonly Yard _yard = new();
    private string _saved = "";

    protected override Component? HeadAssets => Markup.Title["number read"];

    protected override string? HtmlLang => "en";

    protected override Component? Render() =>
    [
        P.Id("saved")[$"saved={_saved}"],
        P.Id("model")[Describe()],
        Form.Model(_yard).OnSubmit(Save)[
            Ui.Field[Ui.FieldLabel["Weight"], Ui.Input.Bind(() => _yard.Weight).Validate(static weight => Rules.Given(weight)).Id("weight")],
            Ui.Field[Ui.FieldLabel["Count"], Ui.Input.Bind(() => _yard.Count).Id("count")],
            Ui.Field[Ui.FieldLabel["Price"], Ui.Input.Bind(() => _yard.Price).Id("price")],
            Ui.Field[Ui.FieldLabel["Ratio"], Ui.Input.Bind(() => _yard.Ratio).Id("ratio")],
            Ui.Field[Ui.FieldLabel["Day"], Ui.Input.Bind(() => _yard.Day).Id("day")],
            Ui.Field[Ui.FieldLabel["At"], Ui.Input.Bind(() => _yard.At).Id("at")],
            Ui.Field[Ui.FieldLabel["When"], Ui.Input.Bind(() => _yard.When).Id("when")],
            Ui.Field[Ui.FieldLabel["Live"], Ui.Input.Bind(() => _yard.Live).Live().Id("live")],
            Ui.Field[Ui.FieldLabel["Blur"], Ui.Input.Bind(() => _yard.Blur).Blur().Id("blur")],
            Ui.Button.Submit.Id("save")["Save"]
        ]
    ];

    private string Describe() => FormattableString.Invariant(
        $"weight={_yard.Weight} count={_yard.Count} price={_yard.Price} ratio={_yard.Ratio} day={_yard.Day:yyyy-MM-dd} at={_yard.At:HH:mm} when={_yard.When:s} live={_yard.Live} blur={_yard.Blur}");

    private void Save(Yard yard) => _saved = Describe();

    private sealed class Yard
    {
        public int? Weight { get; set; }

        public long Count { get; set; }

        public decimal? Price { get; set; }

        public double Ratio { get; set; }

        public DateOnly? Day { get; set; }

        public TimeOnly? At { get; set; }

        public DateTime? When { get; set; }

        public int? Live { get; set; }

        public int? Blur { get; set; }
    }
}
