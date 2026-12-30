using System.Globalization;
using System.Text.Json;
using Rask.Testing;
using Rask.Values;

namespace UiTests;

public sealed class Bill
{
    public decimal? Rate { get; set; }

    public int Year { get; set; } = 2026;

    public Money? Total { get; set; }
}

public sealed partial class AmountTests : ComponentTest
{
    private readonly Bill _bill = new();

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
        var page = Render(() => Ui.Input.Bind(() => _bill.Rate).Live());
        var shown = page.Find("input").Attribute("value");

        await Type(page, "input", "9 876,25");

        Assert.Equal("1 234,5", shown?.Replace(' ', ' ').Replace(' ', ' '));
        Assert.Equal(9876.25m, _bill.Rate);
    });

    [Fact]
    public Task A_whole_number_has_no_groups() => In("hu-HU", () =>
    {
        var page = Render(() => Ui.Input.Bind(() => _bill.Year));

        Assert.Equal("2026", page.Find("input").Attribute("value"));
        return Task.CompletedTask;
    });

    [Fact]
    public Task Money_stands_beside_its_currency_and_keeps_its_amount_in_another() => In("hu-HU", async () =>
    {
        var page = Render(() => Ui.Input.Bind(() => _bill.Total));

        await Type(page, "input", "1 500");
        await Type(page, "select", "EUR");

        Assert.Equal(new Money(1500, Currency.EUR), _bill.Total);
        Assert.Contains("input-group-addon", page.Html, StringComparison.Ordinal);
    });
}
