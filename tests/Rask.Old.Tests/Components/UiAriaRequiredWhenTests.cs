using Rask.Core;
using Rendered = Rask.Testing.Rendered;

namespace Rask.OldTests.Components;

using static Rask.Markup;

/// <summary>
///     A kit control required only in some cases — <c>.AriaRequired(() =&gt; m.IsCompany)</c> — says so while its
///     condition holds: <c>aria-required</c> on the control and the <em>Required</em> badge beside its label, both from the
///     same answer. While the condition does not hold, a field its own type requires still says so.
/// </summary>
public partial class UiAriaRequiredWhenTests
{
    [Fact]
    public void A_condition_that_holds_draws_the_badge_and_aria_required()
    {
        var buyer = new Buyer { IsCompany = true };

        var html = Form.Model(buyer)[Ui.Input.Bind(() => buyer.VatNumber).Label("VAT number").AriaRequired(() => buyer.IsCompany)].ToHtml();

        Assert.Contains(">Required</span>", html, StringComparison.Ordinal);
        Assert.Contains("aria-required=\"true\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public void A_condition_that_does_not_hold_draws_neither()
    {
        var buyer = new Buyer();

        var html = Form.Model(buyer)[Ui.Input.Bind(() => buyer.VatNumber).Label("VAT number").AriaRequired(() => buyer.IsCompany)].ToHtml();

        Assert.DoesNotContain("Required", html, StringComparison.Ordinal);
        Assert.DoesNotContain("aria-required", html, StringComparison.Ordinal);
    }

    [Fact]
    public void The_condition_is_asked_again_as_the_control_is_drawn_again()
    {
        var buyer = new Buyer();
        var page = Rendered.Render(() => Form.Model(buyer)[
            Ui.Input.Bind(() => buyer.VatNumber).Label("VAT number").Id("vat").AriaRequired(() => buyer.IsCompany)
        ]);
        var before = page.Find("#vat").Attribute("aria-required");

        buyer.IsCompany = true;
        page.Render();

        Assert.Null(before);
        Assert.Equal("true", page.Find("#vat").Attribute("aria-required"));
        Assert.Contains(">Required</span>", page.Html, StringComparison.Ordinal);
    }

    [Fact]
    public void A_field_its_type_requires_keeps_its_badge_while_the_condition_does_not_hold()
    {
        var buyer = new Buyer();

        var html = Form.Model(buyer)[Ui.Input.Bind(() => buyer.Floor).Label("Floor").AriaRequired(() => buyer.IsCompany)].ToHtml();

        Assert.Contains(">Required</span>", html, StringComparison.Ordinal);
    }

    [Fact]
    public void A_badge_the_call_site_gives_still_wins_over_the_condition()
    {
        var buyer = new Buyer { IsCompany = true };

        var html = Form.Model(buyer)[Ui.Textarea.Bind(() => buyer.VatNumber).Label("VAT").Badge("Company only").AriaRequired(() => buyer.IsCompany)].ToHtml();

        Assert.Contains(">Company only</span>", html, StringComparison.Ordinal);
        Assert.Contains("aria-required=\"true\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public void A_select_and_a_date_picker_take_the_condition_too()
    {
        var buyer = new Buyer { IsCompany = true };

        var select = Form.Model(buyer)[Ui.Select.Bind(() => buyer.Country).Label("Country").AriaRequired(() => buyer.IsCompany)[
            Ui.SelectOption.Value("HU")["Hungary"]]].ToHtml();
        var date = Form.Model(buyer)[Ui.DatePicker.Bind(() => buyer.Founded).Label("Founded").AriaRequired(() => buyer.IsCompany)].ToHtml();

        Assert.Contains(">Required</span>", select, StringComparison.Ordinal);
        Assert.Contains(">Required</span>", date, StringComparison.Ordinal);
    }

    [Fact]
    public void A_radio_group_says_it_on_the_radiogroup_and_shows_the_badge()
    {
        var buyer = new Buyer { IsCompany = true };

        var html = Form.Model(buyer)[Ui.RadioGroup.Bind(() => buyer.Country).Label("Country").AriaRequired(() => buyer.IsCompany)[
            Ui.Radio.Value("HU").Label("Hungary"),
            Ui.Radio.Value("AT").Label("Austria")]].ToHtml();

        Assert.Matches("role=\"radiogroup\"[^>]*aria-required=\"true\"|aria-required=\"true\"[^>]*role=\"radiogroup\"", html);
        Assert.Contains(">Required</span>", html, StringComparison.Ordinal);
    }

    [Fact]
    public void A_file_upload_says_it_on_its_file_input_while_the_condition_holds()
    {
        var buyer = new Buyer { IsCompany = true };

        var required = Ui.FileUpload.Label("Company register").AriaRequired(() => buyer.IsCompany)[
            Ui.FileUploadDropzone.Heading("Drop the extract here")].ToHtml();
        buyer.IsCompany = false;
        var optional = Ui.FileUpload.Label("Company register").AriaRequired(() => buyer.IsCompany)[
            Ui.FileUploadDropzone.Heading("Drop the extract here")].ToHtml();

        Assert.Matches("type=\"file\"[^>]*aria-required=\"true\"|aria-required=\"true\"[^>]*type=\"file\"", required);
        Assert.Contains(">Required</span>", required, StringComparison.Ordinal);
        Assert.DoesNotContain("aria-required", optional, StringComparison.Ordinal);
        Assert.DoesNotContain("Required", optional, StringComparison.Ordinal);
    }

    private sealed class Buyer
    {
        public bool IsCompany { get; set; }

        public string? VatNumber { get; set; }

        public string? Country { get; set; }

        public DateOnly? Founded { get; set; }

        public int Floor { get; set; }
    }
}
