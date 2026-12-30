using Rask.Core;
using Rask.Values;
using Rendered = Rask.Testing.Rendered;

namespace Rask.OldTests.Components;

using static Rask.Markup;

/// <summary>
///     A select bound to a class value Rask names by its code — a <see cref="Country" />, a <see cref="Currency" /> — picks
///     it by that code, and a required one says so through <c>Rules.Given</c> until something is picked.
/// </summary>
public class UiSelectCountryTests
{
    private sealed class Partner
    {
        public Country? Country { get; set; }

        public Currency? Currency { get; set; }
    }

    private static Component[] Countries() =>
    [
        Ui.SelectOption.Value(Country.HU)["Hungary"],
        Ui.SelectOption.Value(Country.AT)["Austria"],
    ];

    [Fact]
    public async Task A_required_country_picker_says_it_is_required_until_one_is_picked()
    {
        var partner = new Partner();
        var saves = 0;
        var page = Rendered.Render(() => Form.Model(partner).OnSubmit(() => saves++)[
            Ui.Select.Bind(() => partner.Country).Validate(Rules.Given).Placeholder("Choose…").Label("Country").Id("country")[Countries()]
        ]);

        await page.On("form").Submit();
        var refused = page.TextOf("#country-error");
        await page.On("select").Change("AT");
        await page.On("form").Submit();

        Assert.Equal("This field is required.", refused);
        Assert.Equal(Country.AT, partner.Country);
        Assert.Equal(1, saves);
    }

    [Fact]
    public async Task A_currency_picker_writes_the_currency_its_code_names()
    {
        var partner = new Partner();
        var page = Rendered.Render(() => Form.Model(partner)[
            Ui.Select.Bind(() => partner.Currency).Validate(Rules.Given).Label("Currency")[
                Ui.SelectOption.Value(Currency.HUF)["Forint"],
                Ui.SelectOption.Value(Currency.EUR)["Euro"]
            ]
        ]);

        await page.On("select").Change("EUR");

        Assert.Equal(Currency.EUR, partner.Currency);
    }
}
