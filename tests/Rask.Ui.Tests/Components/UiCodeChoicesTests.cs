using System.ComponentModel.DataAnnotations;
using Rask.Values;
using Page = Rask.Testing.Page;

namespace Rask.UiTests.Components;

/// <summary>A currency kept in code, one of them retired.</summary>
public sealed partial record UiCodeCurrency : Code
{
    [Display(Name = "Forint")]
    public static readonly UiCodeCurrency Huf = new(1, "HUF");

    [Display(Name = "Euro")]
    public static readonly UiCodeCurrency Eur = new(2, "EUR");

    [Retired]
    [Display(Name = "Belarusian rouble")]
    public static readonly UiCodeCurrency Byr = new(3, "BYR");
}

/// <summary>
///     A select or a radio group bound to a code with no options written offers the code's values by their names, the
///     retired ones left out unless the field already holds one.
/// </summary>
public sealed class UiCodeChoicesTests
{
    private sealed class Invoice
    {
        public UiCodeCurrency Currency { get; set; } = UiCodeCurrency.Huf;
    }

    [Fact]
    public void A_select_of_a_code_offers_its_values_not_retired_by_their_names()
    {
        var invoice = new Invoice();

        var html = Page.Render(() => Ui.Select.Bind(() => invoice.Currency).Label("Currency")).Html;

        Assert.Contains(">Forint<", html, StringComparison.Ordinal);
        Assert.Contains(">Euro<", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Belarusian rouble", html, StringComparison.Ordinal);
    }

    [Fact]
    public void A_select_holding_a_retired_value_still_shows_it()
    {
        var invoice = new Invoice { Currency = UiCodeCurrency.Byr };

        var html = Page.Render(() => Ui.Select.Bind(() => invoice.Currency).Label("Currency")).Html;

        Assert.Contains("Belarusian rouble", html, StringComparison.Ordinal);
        Assert.Contains(">Forint<", html, StringComparison.Ordinal);
    }

    [Fact]
    public void A_radio_group_of_a_code_draws_one_radio_per_value_not_retired()
    {
        var invoice = new Invoice { Currency = UiCodeCurrency.Eur };

        var html = Page.Render(() => Ui.RadioGroup.Bind(() => invoice.Currency).Label("Currency")).Html;

        Assert.Equal(2, html.Split("type=\"radio\"").Length - 1);
        Assert.Single(html.Split(" checked").Skip(1));
        Assert.Contains(">Euro<", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Belarusian rouble", html, StringComparison.Ordinal);
    }
}
