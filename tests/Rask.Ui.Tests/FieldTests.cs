using System.ComponentModel.DataAnnotations;
using Rask.Testing;

namespace UiTests;

public enum Kind { Letter, Box }

public sealed class Order
{
    [Display(Name = "Full name")] public string Name { get; set; } = "";
    public string? HomeTown { get; set; }
    public Kind Kind { get; set; } = Kind.Box;
    public DateOnly? Day { get; set; }
    public DateTime? Moment { get; set; }
    public bool Insured { get; set; }
    public Guid Company { get; set; }
}

public sealed partial class FieldTests : ComponentTest
{
    private readonly Order _order = new();

    [Fact]
    public void A_bound_field_draws_the_label_and_a_control_that_the_label_names()
    {
        var page = Render(Ui.Field.Bind(() => _order.Name));

        Assert.Contains("for=\"f-name\"", page.Html, StringComparison.Ordinal);
        Assert.Contains("Full name</label>", page.Html, StringComparison.Ordinal);
        Assert.Contains("id=\"f-name\" class=\"ui-input\"", page.Html, StringComparison.Ordinal);
    }

    [Fact]
    public void A_member_without_a_display_name_is_called_by_its_own_words()
    {
        var page = Render(Ui.Field.Bind(() => _order.HomeTown));

        Assert.Contains("Home town</label>", page.Html, StringComparison.Ordinal);
    }

    [Fact]
    public void A_control_written_inside_takes_the_fields_member_and_keeps_its_own_steps()
    {
        var page = Render(Ui.Field.Bind(() => _order.Name)[Ui.Input.Placeholder("Ada").Class("w-40")]);

        Assert.Contains("ui-input w-40", page.Html, StringComparison.Ordinal);
        Assert.Contains("placeholder=\"Ada\"", page.Html, StringComparison.Ordinal);
        Assert.Contains("id=\"f-name\"", page.Html, StringComparison.Ordinal);
        Assert.Contains("Full name</label>", page.Html, StringComparison.Ordinal);
    }

    [Fact]
    public void A_written_label_is_the_only_one()
    {
        var page = Render(Ui.Field.Bind(() => _order.Name)[Ui.FieldLabel["Who"]]);

        Assert.Contains("Who</label>", page.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("Full name", page.Html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("select-trigger", 0)]
    [InlineData("popover-trigger", 1)]
    [InlineData("type=\"time\"", 2)]
    [InlineData("type=\"checkbox\"", 3)]
    public void The_control_follows_the_members_type(string drawn, int member)
    {
        Component field = member switch
        {
            0 => Ui.Field.Bind(() => _order.Kind),
            1 => Ui.Field.Bind(() => _order.Day),
            2 => Ui.Field.Bind(() => _order.Moment),
            _ => Ui.Field.Bind(() => _order.Insured),
        };

        var page = Render(field);

        Assert.Contains(drawn, page.Html, StringComparison.Ordinal);
    }

    [Fact]
    public void An_id_without_its_rows_says_so_at_once()
    {
        var refused = Assert.ThrowsAny<Exception>(() => Render(Ui.Field.Bind(() => _order.Company)));

        Assert.Contains("Ui.Combobox.Items(", refused.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_refused_field_is_marked_and_its_message_stands_under_the_control_once()
    {
        var page = Render(Form.Model(_order).OnSubmit(_ => { })[
            Ui.Field[Ui.FieldLabel["Name"], Ui.Input.Bind(() => _order.Name).Validate(_ => ["No."])], Ui.Button.Submit["Save"]]);

        await page.On("form").Submit();

        Assert.Contains("data-invalid=\"true\"", page.Html, StringComparison.Ordinal);
        Assert.Single(page.Html.Split("role=\"alert\"")[1..]);
        Assert.Contains("aria-describedby=\"f-name-error\"", page.Html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task What_is_picked_in_a_control_of_the_kits_own_answers_the_forms_refusal_at_once()
    {
        _order.Day = new DateOnly(2026, 3, 4);
        var page = Render(Form.Model(_order).OnSubmit(_ => { })[
            Ui.Field[Ui.FieldLabel["Day"], Ui.DatePicker.Bind(() => _order.Day).Validate(day => day?.Day == 4 ? ["Closed that day."] : [])], Ui.Button.Submit["Save"]]);
        await page.On("form").Submit();
        var refused = page.Html;

        await page.On("[data-day=\"2026-03-05\"]").Click();
        await page.On("form").Submit();
        await page.On("[data-day=\"2026-03-04\"]").Click();
        var pickedAgain = page.Html;
        await page.On("[data-day=\"2026-03-05\"]").Click();

        Assert.Contains("Closed that day.", refused, StringComparison.Ordinal);
        Assert.Contains("Closed that day.", pickedAgain, StringComparison.Ordinal);
        Assert.DoesNotContain("Closed that day.", page.Html, StringComparison.Ordinal);
    }

    [Fact]
    public void A_field_the_form_has_nothing_against_draws_no_message()
    {
        var page = Render(Form.Model(_order).OnSubmit(_ => { })[Ui.Field[Ui.FieldLabel["Name"], Ui.Input.Bind(() => _order.Name)]]);

        Assert.DoesNotContain("role=\"alert\"", page.Html, StringComparison.Ordinal);
    }

    [Fact]
    public void A_written_error_wins_over_the_drawn_one()
    {
        var page = Render(Ui.Field[Ui.FieldError["Mine."], Ui.Input.Bind(() => _order.Name)]);

        Assert.Single(page.Html.Split("role=\"alert\"")[1..]);
        Assert.True(page.Html.IndexOf("Mine.", StringComparison.Ordinal) < page.Html.IndexOf("ui-input", StringComparison.Ordinal));
    }

    [Fact]
    public void A_field_without_a_bound_control_is_plain_markup()
    {
        var page = Render(Ui.Field[Ui.FieldLabel.For("a")["A"], Ui.Input.Id("a")]);

        Assert.DoesNotContain("aria-describedby", page.Html, StringComparison.Ordinal);
        Assert.Contains("for=\"a\"", page.Html, StringComparison.Ordinal);
    }

    [Fact]
    public void A_button_spaces_its_icon_by_where_it_stands()
    {
        var page = Render(Ui.Button[Lucide.Plus, "New"]);

        Assert.Contains("data-icon=\"inline-start\"", page.Html, StringComparison.Ordinal);
        Assert.Contains("ui-button-variant-default ui-button-size-default", page.Html, StringComparison.Ordinal);
    }
}
