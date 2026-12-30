using System.ComponentModel.DataAnnotations;
using Rask.Values;
using Rendered = Rask.Testing.Rendered;

namespace Rask.OldTests.Components;

/// <summary>A package type kept in code, one of them retired.</summary>
public sealed partial record UiCodePackage : Code
{
    [Display(Name = "Box")]
    public static readonly UiCodePackage Box = new(1, "D");

    [Display(Name = "Bag")]
    public static readonly UiCodePackage Bag = new(2, "AB");

    [Retired]
    [Display(Name = "Old crate")]
    public static readonly UiCodePackage Crate = new(3, "L");
}

/// <summary>
///     A select or a radio group bound to a code with no options written offers the code's values by their names, the
///     retired ones left out unless the field already holds one.
/// </summary>
public sealed class UiCodeChoicesTests
{
    private sealed class Invoice
    {
        public UiCodePackage PackageType { get; set; } = UiCodePackage.Box;
    }

    [Fact]
    public void A_select_of_a_code_offers_its_values_not_retired_by_their_names()
    {
        var invoice = new Invoice();

        var html = Rendered.Render(() => Ui.Select.Bind(() => invoice.PackageType).Label("PackageType")).Html;

        Assert.Contains(">Box<", html, StringComparison.Ordinal);
        Assert.Contains(">Bag<", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Old crate", html, StringComparison.Ordinal);
    }

    [Fact]
    public void A_select_holding_a_retired_value_still_shows_it()
    {
        var invoice = new Invoice { PackageType = UiCodePackage.Crate };

        var html = Rendered.Render(() => Ui.Select.Bind(() => invoice.PackageType).Label("PackageType")).Html;

        Assert.Contains("Old crate", html, StringComparison.Ordinal);
        Assert.Contains(">Box<", html, StringComparison.Ordinal);
    }

    [Fact]
    public void A_radio_group_of_a_code_draws_one_radio_per_value_not_retired()
    {
        var invoice = new Invoice { PackageType = UiCodePackage.Bag };

        var html = Rendered.Render(() => Ui.RadioGroup.Bind(() => invoice.PackageType).Label("PackageType")).Html;

        Assert.Equal(2, html.Split("type=\"radio\"").Length - 1);
        Assert.Single(html.Split(" checked").Skip(1));
        Assert.Contains(">Bag<", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Old crate", html, StringComparison.Ordinal);
    }
}
