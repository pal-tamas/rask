using System.ComponentModel.DataAnnotations;
using Rask.Testing;
using Rask.Values;

namespace UiTests;

/// <summary>A wrapping kept in code, one of them retired.</summary>
public sealed partial record Wrapping : Code
{
    [Display(Name = "Box")]
    public static readonly Wrapping Box = new(1, "B");

    [Display(Name = "Bag")]
    public static readonly Wrapping Bag = new(2, "G");

    [Retired]
    [Display(Name = "Old crate")]
    public static readonly Wrapping Crate = new(3, "C");
}

public readonly partial record struct DepotId(int Value);

public sealed class Delivery
{
    public Wrapping Wrapping { get; set; } = Wrapping.Box;

    public Country? Country { get; set; }

    public DepotId? Depot { get; set; }

    public bool? Paid { get; set; }
}

/// <summary>What a select is over beside enums and text: codes, countries, typed ids, a yes or no.</summary>
public sealed partial class SelectValuesTests : MarkupTest
{
    private static readonly ChoiceRow<DepotId>[] Depots = [new(new DepotId(3), "North"), new(new DepotId(5), "South")];

    private readonly Delivery _delivery = new();

    private static string[] Rows(Rendered page) => [.. page.FindAll("[role=\"option\"]").Select(static row => row.TextContent.Trim())];

    private static string Says(Rendered page) => page.TextOf("[data-slot=\"select-value\"]");

    [Fact]
    public async Task A_code_offers_its_values_that_are_not_retired_and_a_press_writes_one()
    {
        var page = Render(() => Ui.Field.Bind(() => _delivery.Wrapping));

        await page.On("[data-rask-list-text=\"Bag\"]").Click();

        Assert.Equal(["Box", "Bag"], Rows(page));
        Assert.Equal(Wrapping.Bag, _delivery.Wrapping);
    }

    [Fact]
    public void A_retired_value_a_member_still_holds_is_shown()
    {
        _delivery.Wrapping = Wrapping.Crate;

        var page = Render(() => Ui.Select.Bind(() => _delivery.Wrapping));

        Assert.Equal("Old crate", Says(page));
    }

    // With no items written the two groups drew nothing at all for a code.
    [Fact]
    public async Task A_radio_group_and_a_toggle_group_offer_a_codes_values_and_the_retired_one_that_is_held()
    {
        _delivery.Wrapping = Wrapping.Crate;
        var radios = Render(() => Ui.RadioGroup.Bind(() => _delivery.Wrapping));
        var toggles = Render(() => Ui.ToggleGroup.Bind(() => _delivery.Wrapping));
        var offered = (string.Join(' ', radios.FindAll("label").Select(static l => l.TextContent.Trim())), string.Join(' ', toggles.FindAll("button").Select(static b => b.TextContent.Trim())));
        var held = radios.FindAll("input").Select(static i => i.Attribute("checked") is not null).ToArray();

        await toggles.Click("Box");
        var (taken, after) = (_delivery.Wrapping, Render(() => Ui.RadioGroup.Bind(() => _delivery.Wrapping)).FindAll("label").Count);

        Assert.Equal(("Box Bag Old crate", "Box Bag Old crate"), offered);
        Assert.Equal([false, false, true], held);
        Assert.Equal((Wrapping.Box, 2), (taken, after));
    }

    [Fact]
    public async Task The_browsers_own_list_offers_a_codes_values_too()
    {
        var page = Render(() => Ui.NativeSelect.Bind(() => _delivery.Wrapping));

        await page.On("select").Raise("change", "{\"value\":\"" + page.FindAll("option")[1].Attribute("value") + "\"}");

        Assert.Equal(["Box", "Bag"], page.FindAll("option").Select(static o => o.TextContent.Trim()));
        Assert.Equal(Wrapping.Bag, _delivery.Wrapping);
    }

    [Fact]
    public async Task A_country_is_picked_from_the_ones_handed_over()
    {
        var page = Render(() => Ui.Select.Bind(() => _delivery.Country).Items([Country.HU, Country.AT], c => c.Code));

        await page.On("[data-rask-list-text=\"AT\"]").Click();

        Assert.Equal(Country.AT, _delivery.Country);
        Assert.Equal("AT", Says(page));
    }

    [Fact]
    public async Task A_typed_id_is_named_and_written_as_it_is()
    {
        _delivery.Depot = new DepotId(3);
        var page = Render(() => Ui.Select.Bind(() => _delivery.Depot).Items(Depots));
        var before = Says(page);

        await page.On("[data-rask-list-text=\"South\"]").Click();

        Assert.Equal("North", before);
        Assert.Equal(new DepotId(5), _delivery.Depot);
        Assert.Equal("South", Depots.Name(_delivery.Depot));
    }

    [Fact]
    public async Task A_yes_or_no_that_may_be_neither_is_picked_and_taken_back()
    {
        ChoiceRow<bool>[] answers = [new(true, "Yes"), new(false, "No")];
        var page = Render(() => Ui.Select.Bind(() => _delivery.Paid).Items(answers).Placeholder("All"));

        await page.On("[data-rask-list-text=\"No\"]").Click();
        var no = _delivery.Paid;
        await page.On("[data-rask-list-text=\"All\"]").Click();

        Assert.False(no);
        Assert.Null(_delivery.Paid);
    }

    [Fact]
    public void A_member_with_no_values_of_its_own_asks_for_its_rows()
    {
        var error = Assert.ThrowsAny<Exception>(() => Render(() => Ui.Select.Bind(() => _delivery.Paid)));

        Assert.Contains(".Items(", error.ToString(), StringComparison.Ordinal);
    }
}
