using System.Globalization;
using Rask.Core;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using Rask.Values;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>A price with two decimals at most.</summary>
public sealed partial record PastedPrice(decimal Value) : Number(Value, Scale: 2);

/// <summary>A bill, for the request its entry takes.</summary>
public sealed partial class PastedBill : Rask.Data.Aggregate<int>
{
    private PastedBill() { } // EF materialization

    /// <summary>What it asks for.</summary>
    public PastedPrice? Price { get; private set; }

    /// <summary>A new bill.</summary>
    public static Task<PastedBill> Create(CreateRequest r) => Create<PastedBill>(r);
}

/// <summary>An amount pasted into a field with the reader's marks, in a real browser: what can be read without doubt is read, and the rest keeps its text and is told of.</summary>
public sealed class PastedAmountTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    /// <summary>A text, what the field shows once the page has answered, what is saved, and what is said under the field. Every other spelling: AmountTests (Rask.Ui.Tests).</summary>
    public static TheoryData<string, (string Text, string Shown, string Saved, string? Said)[]> Pasted => new()
    {
        {
            "hu-HU",
            [
                ("1\u00a0234\u00a0567,8", "1 234 567,80", "1234567.80", null),
                ("1.234.567,89", "1 234 567,89", "1234567.89", null),
                ("\u221212,5", "-12,50", "-12.5", null),
                ("1,5E+05", "150 000,00", "150000", null),
                ("12,345", "12,345", "-", "Legfeljebb 2 tizedesjegy adható meg."),
                ("12,5 Ft", "12,5 Ft", "-", "Számot adjon meg."),
            ]
        },
        {
            "en-US",
            [
                ("1 234 567,89", "1,234,567.89", "1234567.89", null),
                ("12,34", "12,34", "-", "Enter a number."),
                ("12.345", "12.345", "-", "Enter at most 2 decimal places."),
                ("12-5", "12-5", "-", "Enter a number."),
            ]
        },
    };

    [Theory]
    [MemberData(nameof(Pasted))]
    public async Task What_is_pasted_is_read_when_it_can_be_one_number_only_and_otherwise_stays_and_is_told_of(
        string locale, (string Text, string Shown, string Saved, string? Said)[] pasted)
    {
        await using var session = await HookSession.OpenAsync<PastedAmountPage>(
            playwright, new() { Locale = locale, Permissions = ["clipboard-read", "clipboard-write"] }, journey: nameof(PastedAmountTests) + "-" + locale,
            cultures: languages =>
            {
                languages.SupportedCultures.Add(Culture.En);
                languages.SupportedCultures.Add(Culture.Hu);
            });
        var page = session.Page;
        var price = page.Locator("#price");
        var said = page.Locator("[data-slot=field-error]");

        foreach (var (text, shown, saved, refused) in pasted)
        {
            await session.StepAsync($"\"{text}\" pasted and saved", async () =>
            {
                await ReadyAsync(session);
                await page.EvaluateAsync("text => navigator.clipboard.writeText(text)", text);
                await price.FocusAsync();
                await page.Keyboard.PressAsync("ControlOrMeta+v");
                await page.ClickAsync("#save");

                await Expect(page.Locator("#tries")).ToHaveTextAsync(refused is null ? "1" : "0");
                await Expect(said).ToHaveTextAsync(refused is null ? [] : [refused]);
                await Expect(price).ToHaveValueAsync(new System.Text.RegularExpressions.Regex("^" + System.Text.RegularExpressions.Regex.Escape(shown).Replace("\\ ", "\\s", StringComparison.Ordinal) + "$"));
                await Expect(page.Locator("#saved")).ToHaveTextAsync(saved);
            });
        }

        await session.StepAsync("a refused text is corrected a key at a time, and a decimal too many that is typed does not appear", async () =>
        {
            var mark = locale is "hu-HU" ? "," : ".";
            await ReadyAsync(session);
            await price.FillAsync("12" + mark + "345");
            await page.ClickAsync("#save");
            await Expect(said).ToHaveCountAsync(1);
            await price.PressAsync("End");
            await price.PressAsync("Backspace");
            await Expect(price).ToHaveValueAsync("12" + mark + "34");
            await price.PressAsync("9");
            await Expect(price).ToHaveValueAsync("12" + mark + "34");
            await page.ClickAsync("#save");

            await Expect(page.Locator("#saved")).ToHaveTextAsync("12.34");
            await Expect(said).ToHaveCountAsync(0);
        });
    }

    private static async Task ReadyAsync(HookSession session)
    {
        await session.Page.GotoAsync(session.BaseUrl + "/");
        await session.Page.ClickAsync("#ready");
        await Expect(session.Page.Locator("#is-ready")).ToHaveTextAsync("ready");
    }
}

/// <summary>A form of a price.</summary>
public sealed partial class PastedAmountPage : Component
{
    private readonly PastedBill.CreateRequest _bill = new();
    private bool _ready;
    private int _tries;
    private string _saved = "-";

    protected override Component? HeadAssets => Markup.Title["pasted amounts"];

    protected override string? HtmlLang => "en";

    protected override Component? Render() =>
    [
        P.Id("is-ready")[_ready ? "ready" : "loading"],
        Button.Id("ready").OnClick(() => _ready = true)["ready"],
        P.Id("saved")[_saved],
        P.Id("tries")[$"{_tries}"],
        Form.Model(_bill).OnSubmit(Save)[
            Ui.Field[Ui.Input.Bind(() => _bill.Price).Id("price")],
            Ui.Button.Submit.Id("save")["Save"]]
    ];

    private void Save()
    {
        _tries++;
        _saved = string.Create(CultureInfo.InvariantCulture, $"{_bill.Price}");
    }
}
