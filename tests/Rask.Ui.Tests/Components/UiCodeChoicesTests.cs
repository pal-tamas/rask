using System.ComponentModel.DataAnnotations;
using Rask.Values;
using Rendered = Rask.Testing.Rendered;

namespace Rask.UiTests.Components;

/// <summary>A fuel type kept in code, one of them retired.</summary>
public sealed partial record UiCodeFuel : Code
{
    [Display(Name = "Diesel")]
    public static readonly UiCodeFuel Diesel = new(1, "D");

    [Display(Name = "AdBlue")]
    public static readonly UiCodeFuel AdBlue = new(2, "AB");

    [Retired]
    [Display(Name = "Leaded petrol")]
    public static readonly UiCodeFuel Leaded = new(3, "L");
}

/// <summary>
///     A select or a radio group bound to a code with no options written offers the code's values by their names, the
///     retired ones left out unless the field already holds one.
/// </summary>
public sealed class UiCodeChoicesTests
{
    private sealed class Invoice
    {
        public UiCodeFuel FuelType { get; set; } = UiCodeFuel.Diesel;
    }

    [Fact]
    public void A_select_of_a_code_offers_its_values_not_retired_by_their_names()
    {
        var invoice = new Invoice();

        var html = Rendered.Render(() => Ui.Select.Bind(() => invoice.FuelType).Label("FuelType")).Html;

        Assert.Contains(">Diesel<", html, StringComparison.Ordinal);
        Assert.Contains(">AdBlue<", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Leaded petrol", html, StringComparison.Ordinal);
    }

    [Fact]
    public void A_select_holding_a_retired_value_still_shows_it()
    {
        var invoice = new Invoice { FuelType = UiCodeFuel.Leaded };

        var html = Rendered.Render(() => Ui.Select.Bind(() => invoice.FuelType).Label("FuelType")).Html;

        Assert.Contains("Leaded petrol", html, StringComparison.Ordinal);
        Assert.Contains(">Diesel<", html, StringComparison.Ordinal);
    }

    [Fact]
    public void A_radio_group_of_a_code_draws_one_radio_per_value_not_retired()
    {
        var invoice = new Invoice { FuelType = UiCodeFuel.AdBlue };

        var html = Rendered.Render(() => Ui.RadioGroup.Bind(() => invoice.FuelType).Label("FuelType")).Html;

        Assert.Equal(2, html.Split("type=\"radio\"").Length - 1);
        Assert.Single(html.Split(" checked").Skip(1));
        Assert.Contains(">AdBlue<", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Leaded petrol", html, StringComparison.Ordinal);
    }
}
