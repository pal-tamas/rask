using System.Globalization;
using Rask.Values;
using Rendered = Rask.Testing.Rendered;

namespace Rask.OldTests.Components;

using static Rask.Markup;

/// <summary>A bound <see cref="Money" /> draws itself: its amount in the reader's marks, and its currency beside it.</summary>
public sealed class UiInputMoneyValueTests : IDisposable
{
    private readonly (CultureInfo, CultureInfo) _culture = (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture);

    public UiInputMoneyValueTests() =>
        (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture) = (CultureInfo.GetCultureInfo("en-US"), CultureInfo.GetCultureInfo("en-US"));

    public void Dispose() => (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture) = _culture;

    private sealed class Supply
    {
        public Money? Price { get; set; }

        public Money? TotalEur { get; set; }
    }

    [Fact]
    public void A_free_currency_is_picked_in_a_select_beside_the_amount()
    {
        var model = new Supply { Price = new Money(1234.5m, Currency.HUF) };
        var page = Rendered.Render(() => Form.Model(model)[Ui.Input.Bind(() => model.Price).Label("Price").Id("price")]);

        var (amount, marks, picked) = (page.Find("#price").Attribute("value"), page.Find("#price").Attribute("data-rask-mask-money"),
            page.Find("select option[selected]").Attribute("value"));

        Assert.Equal("1,234.5", amount);
        Assert.Equal(".,2", marks);
        Assert.Equal("HUF", picked);
    }

    [Fact]
    public async Task A_typed_amount_is_money_of_the_picked_currency_and_another_pick_keeps_the_amount()
    {
        var model = new Supply();
        var page = Rendered.Render(() => Form.Model(model)[Ui.Input.Bind(() => model.Price).Label("Price").Id("price")]);

        await page.On("#price").Change("1,270.5");
        await page.On("select").Change("EUR");

        Assert.Equal(new Money(1270.5m, Currency.EUR), model.Price);
    }

    [Fact]
    public void Money_always_of_one_currency_shows_it_after_the_amount_with_no_select()
    {
        FixedCurrencies.Fix(typeof(Supply), nameof(Supply.TotalEur), Currency.EUR);
        var model = new Supply { TotalEur = new Money(99.5m, Currency.EUR) };
        var page = Rendered.Render(() => Form.Model(model)[Ui.Input.Bind(() => model.TotalEur).Label("Total").Id("total")]);

        var (selects, suffix) = (page.FindAll("select").Count, page.TextOf("[data-ui-input-group-suffix]"));

        Assert.Equal(0, selects);
        Assert.Equal("€", suffix);
    }
}
