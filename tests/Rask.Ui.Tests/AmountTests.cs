using System.Globalization;
using System.Text.Json;
using Rask.Core.Forms;
using Rask.Testing;

namespace UiTests;

public sealed class Bill
{
    public decimal? Rate { get; set; }

    public decimal? Price { get; set; }

    public decimal? Percent { get; set; }

    public int Year { get; set; } = 2026;
}

public sealed partial class AmountTests : ComponentTest
{
    private readonly Bill _bill = new();

    static AmountTests() => RaskValidation.RegisterFieldShapes(typeof(Bill), static member => member switch
    {
        nameof(Bill.Price) => new FieldShape(FieldKind.Number, Scale: 2),
        nameof(Bill.Percent) => new FieldShape(FieldKind.Number, Scale: 9),
        _ => null,
    });

    private static async Task In(string culture, Func<Task> test)
    {
        var before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            await test();
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    private static Task Type(Rendered page, string field, string text) => page.On(field).Raise("change", "{\"value\":" + JsonSerializer.Serialize(text) + "}");

    [Fact]
    public Task A_decimal_is_shown_and_read_in_Hungarian_marks() => In("hu-HU", async () =>
    {
        _bill.Rate = 1234.5m;
        var page = Render(() => Ui.Input.Bind(() => _bill.Rate));
        var shown = page.Find("input").Attribute("value");

        await Type(page, "input", "9 876,25");

        Assert.Equal("1 234,5", shown?.Replace(' ', ' ').Replace(' ', ' '));
        Assert.Equal(9876.25m, _bill.Rate);
    });

    // The number pad's dot: 12.5 was stored as 125, with no word of it.
    [Theory]
    [InlineData("12.5", "12.5")]
    [InlineData("1 234.5", "1234.5")]
    [InlineData("1.234", "1.234")]
    public Task A_dot_is_the_decimal_mark_where_it_groups_no_thousands(string typed, string held) => In("hu-HU", async () =>
    {
        var page = Render(() => Ui.Input.Bind(() => _bill.Rate));

        await Type(page, "input", typed);

        Assert.Equal(decimal.Parse(held, CultureInfo.InvariantCulture), _bill.Rate);
    });

    // Pasted, dropped or filled in by the browser (money.ts leaves such a text as it came). On an English page 12,34 was saved as 1234, 1 234 567,89 as
    // 123456789 and \u221212,5 as 125.
    [Theory]
    [InlineData("hu-HU", "1 234 567,89", "1234567.89")]
    [InlineData("hu-HU", "1\u00a0234\u00a0567,89", "1234567.89")]
    [InlineData("hu-HU", "1\u202f234\u202f567,89", "1234567.89")]
    [InlineData("hu-HU", "1.234.567,89", "1234567.89")]
    [InlineData("hu-HU", "1,234,567.89", "1234567.89")]
    [InlineData("hu-HU", "1'234'567.89", "1234567.89")]
    [InlineData("hu-HU", "1.234.567", "1234567")]
    [InlineData("hu-HU", "1.234,5", "1234.5")]
    [InlineData("hu-HU", "-1.234,5", "-1234.5")]
    [InlineData("hu-HU", "\u221212,5", "-12.5")]
    [InlineData("hu-HU", " 12,5 ", "12.5")]
    [InlineData("hu-HU", ",5", "0.5")]
    [InlineData("hu-HU", "1,5E+05", "150000")]
    [InlineData("hu-HU", "1.5e-3", "0.0015")]
    [InlineData("hu-HU", "0,12345678901234", "0.12345678901234")]
    [InlineData("en-US", "1 234 567,89", "1234567.89")]
    [InlineData("en-US", "1.234.567,89", "1234567.89")]
    [InlineData("en-US", "1 234", "1234")]
    [InlineData("en-US", "1,234", "1234")]
    [InlineData("en-US", "1.5e3", "1500")]
    public Task A_number_copied_from_elsewhere_is_read_where_it_can_be_one_only(string culture, string text, string held) => In(culture, async () =>
    {
        var page = Render(() => Ui.Input.Bind(() => _bill.Rate));

        await Type(page, "input", text);

        Assert.Equal(decimal.Parse(held, CultureInfo.InvariantCulture), _bill.Rate);
    });

    [Theory]
    [InlineData("en-US", "12,34")]
    [InlineData("en-US", "1234567,89")]
    [InlineData("en-US", "1,5E+05")]
    [InlineData("hu-HU", "12,5 Ft")]
    [InlineData("hu-HU", "10 hl")]
    [InlineData("hu-HU", "12-5")]
    [InlineData("hu-HU", "1.23.456")]
    [InlineData("hu-HU", "1,2,3")]
    [InlineData("hu-HU", "1e400")]
    [InlineData("hu-HU", "abc")]
    public Task What_could_be_another_number_or_none_is_not_taken_and_is_told_of(string culture, string text) => In(culture, async () =>
    {
        _bill.Rate = 7;
        var page = Render(() => Form.Model(_bill).OnSubmit(static _ => { })[Ui.Field[Ui.Input.Bind(() => _bill.Rate)]]);

        await Type(page, "input", text);

        Assert.Equal(7, _bill.Rate);
        Assert.Equal("Enter a number.", page.Find("[data-slot=\"field-error\"]").TextContent);
    });

    // A rule of two decimals over a price held with three: what is shown is what is held.
    [Fact]
    public Task A_decimal_that_is_held_is_never_left_out() => In("hu-HU", () =>
    {
        _bill.Price = 12.345m;
        var page = Render(() => Ui.Input.Bind(() => _bill.Price));

        Assert.Equal("12,345", page.Find("input").Attribute("value"));
        return Task.CompletedTask;
    });

    // A percent kept with nine decimals, `Number(Value, Scale: 9)`, came back from its decimal(18,9) as "612,000000000".
    // As stored, 10000.0, it was "10 000,0"; a price of two decimals was "10 000,5".
    [Theory]
    [InlineData("10000.0", "10 000", "10 000,00")]
    [InlineData("10000.50", "10 000,5", "10 000,50")]
    [InlineData("0.05", "0,05", "0,05")]
    [InlineData("12.500000000", "12,5", "12,50")] // SQL Server's decimal(18,9)
    [InlineData("612.000000000", "612", "612,00")]
    [InlineData("-3", "-3", "-3,00")]
    public Task It_shows_the_decimals_its_rule_says_and_without_one_no_zero_at_the_end(string stored, string plain, string priced) => In("hu-HU", () =>
    {
        _bill.Rate = _bill.Price = _bill.Percent = decimal.Parse(stored, CultureInfo.InvariantCulture);
        var page = Render(() => Div[Ui.Input.Bind(() => _bill.Rate).Id("rate"), Ui.Input.Bind(() => _bill.Price).Id("price"), Ui.Input.Bind(() => _bill.Percent).Id("percent")]);

        Assert.Equal((plain, priced, plain), (Shown("#rate"), Shown("#price"), Shown("#percent")));
        return Task.CompletedTask;

        string? Shown(string field) => page.Find(field).Attribute("value")?.Replace('\u00a0', ' ').Replace('\u202f', ' ');
    });

    [Fact]
    public Task A_whole_number_has_no_groups() => In("hu-HU", () =>
    {
        var page = Render(() => Ui.Input.Bind(() => _bill.Year));

        Assert.Equal("2026", page.Find("input").Attribute("value"));
        return Task.CompletedTask;
    });
}
