using System.ComponentModel.DataAnnotations;
using Rask.Core.Forms;

#pragma warning disable RASK014 // test-defined Component subclasses have no generated factories

namespace Rask.Core.Tests.Forms;

using static Rask.Markup;

// A model type tells a bound control what its field is (RaskValidation.RegisterFieldShapes), and a text control says
// the fewest characters as minlength — what a value object declares, told to the browser up front.
public partial class FieldShapeTests
{
    static FieldShapeTests()
    {
        RaskValidation.RegisterFieldShapes(typeof(Driver), static name => name == nameof(Driver.Name)
            ? new FieldShape(FieldKind.Text, MaxLength: 40, MinLength: 2)
            : null);
        RaskValidation.RegisterFieldShapes(typeof(Plated), static name => name == nameof(Plated.Vin)
            ? new FieldShape(FieldKind.Text) { Upper = true }
            : null);
        RaskValidation.RegisterFieldShapes(typeof(Dated), static name => name == nameof(Dated.Born)
            ? new FieldShape(FieldKind.Moment) { Input = InputType.Date }
            : null);
        RaskValidation.RegisterFieldShapes(typeof(Leg), static name => name == nameof(Leg.Kind)
            ? new FieldShape(FieldKind.Choice, Options: [new FieldOption(LegKind.Road, "On the road")])
            : null);
    }

    [Fact]
    public void A_bound_input_says_the_fewest_characters_and_leaves_the_most_to_the_message()
    {
        var driver = new Driver();

        var html = Rendered.Render(() => Input.Bind(() => driver.Name).Id("name")).Render();

        Assert.DoesNotContain("maxlength", html, StringComparison.Ordinal);
        Assert.Contains("minlength=\"2\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public void A_bound_textarea_says_the_fewest_characters_and_leaves_the_most_to_the_message()
    {
        var driver = new Driver();

        var html = Rendered.Render(() => Textarea.Bind(() => driver.Name).Id("name")).Render();

        Assert.DoesNotContain("maxlength", html, StringComparison.Ordinal);
        Assert.Contains("minlength=\"2\"", html, StringComparison.Ordinal);
    }

    // Its length is its form: a seventh digit is a slip, not a text to be kept.
    [Fact]
    public void A_one_time_code_says_the_most_too()
    {
        var driver = new Driver();

        var html = Rendered.Render(() => Input.Bind(() => driver.Name).Autocomplete("one-time-code")).Render();

        Assert.Contains("maxlength=\"40\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public void A_length_the_author_set_is_kept()
    {
        var driver = new Driver();

        var html = Rendered.Render(() => Input.Bind(() => driver.Name).MaxLength(10).MinLength(1)).Render();

        Assert.Contains("maxlength=\"10\"", html, StringComparison.Ordinal);
        Assert.Contains("minlength=\"1\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("maxlength=\"40\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("minlength=\"2\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public void A_field_with_no_registered_shape_and_an_input_that_takes_no_length_say_nothing()
    {
        var driver = new Driver();

        var unregistered = Rendered.Render(() => Input.Bind(() => driver.Note)).Render();
        var notText = Rendered.Render(() => Input.Bind(() => driver.Name).Type(InputType.Number)).Render();

        Assert.DoesNotContain("maxlength", unregistered, StringComparison.Ordinal);
        Assert.DoesNotContain("minlength", unregistered, StringComparison.Ordinal);
        Assert.DoesNotContain("maxlength", notText, StringComparison.Ordinal);
        Assert.DoesNotContain("minlength", notText, StringComparison.Ordinal);
    }

    [Fact]
    public void A_shape_is_found_for_a_type_derived_from_the_registered_one_and_kept()
    {
        var derived = new LongLeg();
        var bound = ExpressionAccessor.Parse(() => derived.Kind);

        var first = RaskValidation.ShapeOf(bound);
        var again = RaskValidation.ShapeOf(bound);

        Assert.Equal(FieldKind.Choice, first!.Kind);
        Assert.Equal([new FieldOption(LegKind.Road, "On the road")], first.Options!);
        Assert.Same(first, again);
    }

    [Fact]
    public void A_hand_written_models_editable_attribute_makes_its_input_and_textarea_read_only()
    {
        var contact = new Contact();

        var page = Rendered.Render(() => Div[
            Input.Bind(() => contact.Code).Id("code"),
            Textarea.Bind(() => contact.Code).Id("code-text")
        ]);

        Assert.Equal("text", page.Find("#code").Attribute("type"));
        Assert.True(page.Exists("#code[readonly]"));
        Assert.True(page.Exists("#code-text[readonly]"));
    }

    [Fact]
    public void A_moment_its_shape_types_as_a_date_is_a_date_input_showing_its_day()
    {
        var dated = new Dated { Born = new DateTime(1990, 5, 17, 13, 45, 0, DateTimeKind.Unspecified) };

        var page = Rendered.Render(() => Form.Model(dated)[Input.Bind(() => dated.Born)]);
        var input = page.Find("input");

        Assert.Equal(("date", "1990-05-17"), (input.Attribute("type"), input.Attribute("value")));
    }

    [Fact]
    public async Task An_emptied_text_kept_empty_by_its_display_format_is_written_as_empty_not_null()
    {
        var contact = new Contact { Note = "x", Remark = "y" };

        var page = Rendered.Render(() => Form.Model(contact)[Input.Bind(() => contact.Note).Id("note"), Input.Bind(() => contact.Remark).Id("remark")]);
        await page.On("#note").Change("");
        await page.On("#remark").Change("");

        Assert.Equal("", contact.Note);
        Assert.Null(contact.Remark);
    }

    [Fact]
    public void What_a_models_type_registered_wins_over_the_members_attributes()
    {
        var driver = new Driver();

        var html = Rendered.Render(() => Input.Bind(() => driver.Name)).Render();

        Assert.Contains("minlength=\"2\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("readonly", html, StringComparison.Ordinal);
    }

    [Fact]
    public void A_bound_input_and_textarea_kept_in_capitals_draw_their_text_in_capitals_unless_styled_or_classed()
    {
        var plated = new Plated();

        var page = Rendered.Render(() => Div[
            Input.Bind(() => plated.Vin).Id("input"),
            Textarea.Bind(() => plated.Vin).Id("text"),
            Input.Bind(() => plated.Vin).Id("styled").Style("color:red"),
            Input.Bind(() => plated.Vin).Id("classed").Class("uppercase"),
            Input.Bind(() => plated.Other).Id("other")
        ]);

        Assert.Equal("text-transform:uppercase", page.Find("#input").Attribute("style"));
        Assert.Equal("text-transform:uppercase", page.Find("#text").Attribute("style"));
        Assert.Equal("color:red", page.Find("#styled").Attribute("style"));
        Assert.Null(page.Find("#classed").Attribute("style"));
        Assert.Null(page.Find("#other").Attribute("style"));
    }

    private sealed class Plated
    {
        public string Vin { get; set; } = "";

        public string Other { get; set; } = "";
    }

    private sealed class Contact
    {
        [Editable(false)]
        public string Code { get; set; } = "";

        [DisplayFormat(ConvertEmptyStringToNull = false)]
        public string? Note { get; set; }

        public string? Remark { get; set; }
    }

    private sealed class Dated
    {
        public DateTime Born { get; set; }
    }

    private sealed class Driver
    {
        [Editable(false)]
        public string Name { get; set; } = "";

        public string Note { get; set; } = "";
    }

    private enum LegKind
    {
        Road,
    }

    private class Leg
    {
        public LegKind Kind { get; set; }
    }

    private sealed class LongLeg : Leg;
}
