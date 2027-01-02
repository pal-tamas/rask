namespace Rask.Core.Tests.Forms;

using static Rask.Markup;

// A control required only in some cases announces it while its condition holds: `.AriaRequired(() => m.IsCompany)`. The
// condition is asked each time the control is drawn, so it follows the field it reads.
public sealed class AriaRequiredWhenTests
{
    [Fact]
    public void A_control_says_aria_required_only_while_its_condition_holds()
    {
        var buyer = new Buyer();
        var page = Rendered.Render(() => Input.Bind(() => buyer.VatNumber).Id("vat").AriaRequired(() => buyer.IsCompany));
        var before = page.Find("#vat").Attribute("aria-required");

        buyer.IsCompany = true;
        page.Render();

        Assert.Null(before);
        Assert.Equal("true", page.Find("#vat").Attribute("aria-required"));
    }

    [Fact]
    public void A_condition_that_stops_holding_takes_aria_required_away()
    {
        var buyer = new Buyer { IsCompany = true };
        var page = Rendered.Render(() => Input.Bind(() => buyer.VatNumber).Id("vat").AriaRequired(() => buyer.IsCompany));
        var before = page.Find("#vat").Attribute("aria-required");

        buyer.IsCompany = false;
        page.Render();

        Assert.Equal("true", before);
        Assert.Null(page.Find("#vat").Attribute("aria-required"));
    }

    [Fact]
    public void A_condition_that_does_not_hold_leaves_a_field_its_type_requires_announced()
    {
        var buyer = new Buyer();

        var page = Rendered.Render(() => Input.Bind(() => buyer.Floor).Id("floor").AriaRequired(() => buyer.IsCompany));

        Assert.Equal("true", page.Find("#floor").Attribute("aria-required"));
    }

    [Fact]
    public void A_control_given_no_condition_is_refused()
    {
        var buyer = new Buyer();

        Assert.Throws<ArgumentNullException>(() => Input.Bind(() => buyer.VatNumber).AriaRequired((Func<bool>)null!));
    }

    private sealed class Buyer
    {
        public bool IsCompany { get; set; }

        public string? VatNumber { get; set; }

        public int Floor { get; set; }
    }
}
