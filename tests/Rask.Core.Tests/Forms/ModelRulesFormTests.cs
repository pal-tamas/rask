using Rask.Values;

#pragma warning disable RASK014 // test-defined Component subclasses have no generated factories

namespace Rask.Core.Tests.Forms;

using static Rask.Core.Tests.Markup;

/// <summary>The company a leg is booked for: a typed id a hand-written model holds as it is.</summary>
/// <param name="Value">The number the store gave it.</param>
public readonly partial record struct BookedCompanyId(int Value);

/// <summary>Who drives a leg: a value object of text.</summary>
/// <param name="Value">The name.</param>
public sealed partial record LegDriver(string Value) : Text(Value, MaxLength: 40);

// A form over a model with rules of its own (IRules) asks them with nothing registered: each problem under the member it
// names, as a field is committed and on submit, and one about the whole model as the form's own message. A typed id or a
// value object a hand-written model holds without `?` is required by its type: it starts unset, says so, and an unset one
// is never submitted.
public sealed class ModelRulesFormTests
{
    [Fact]
    public async Task A_rule_the_model_breaks_is_said_under_the_member_it_names_and_the_form_is_not_submitted()
    {
        var leg = new Leg { Start = 50, End = 10 };
        var page = Drawn(leg);

        await page.On("form").Submit("""{"form":{}}""");

        Assert.Equal(Leg.Backwards, page.TextOf("p.end"));
        Assert.False(page.Exists("p.start"));
        Assert.Equal(0, leg.Saves);
    }

    [Fact]
    public async Task A_model_that_keeps_its_rules_is_submitted()
    {
        var leg = new Leg { Start = 10, End = 50 };
        var page = Drawn(leg);

        await page.On("form").Submit("""{"form":{}}""");

        Assert.False(page.Exists("p.end"));
        Assert.Equal(1, leg.Saves);
    }

    [Fact]
    public async Task A_committed_field_says_what_the_rules_say_about_it()
    {
        var leg = new Leg { Start = 10, End = 50 };
        var page = Drawn(leg);

        await page.On("#end").Change("5");

        Assert.Equal(Leg.Backwards, page.TextOf("p.end"));
    }

    [Fact]
    public async Task A_rule_about_the_whole_model_is_the_forms_own_message()
    {
        var leg = new Leg { Start = 10, End = 10 };
        var page = Drawn(leg);

        await page.On("form").Submit("""{"form":{}}""");

        page.Shows(Leg.Standing);
        Assert.Equal(0, leg.Saves);
    }

    [Fact]
    public void A_typed_id_held_without_a_question_mark_starts_unset_and_says_it_is_required()
    {
        var booking = new Booking();

        var page = Page.Render(() => Form.Model(booking)[Input.Bind(() => booking.Company).Id("company")]);

        Assert.Equal(string.Empty, page.Find("#company").Attribute("value") ?? string.Empty);
        Assert.Equal("true", page.Find("#company").Attribute("aria-required"));
    }

    [Fact]
    public async Task An_unset_typed_id_is_refused_as_required_and_never_submitted()
    {
        var booking = new Booking { Driver = LegDriver.Create("Ada") };
        var page = Booked(booking);

        await page.On("form").Submit("""{"form":{}}""");

        Assert.Equal(Rask.Rules.Required, page.TextOf("p.company"));
        Assert.Equal(0, booking.Saves);
    }

    [Fact]
    public async Task An_unset_value_object_is_refused_as_required_and_never_submitted()
    {
        var booking = new Booking { Company = new BookedCompanyId(7) };
        var page = Booked(booking);

        await page.On("form").Submit("""{"form":{}}""");

        Assert.Equal(Rask.Rules.Required, page.TextOf("p.driver"));
        Assert.Equal(0, booking.Saves);
    }

    [Fact]
    public async Task A_typed_id_and_a_value_object_that_are_set_are_submitted()
    {
        var booking = new Booking { Company = new BookedCompanyId(7), Driver = LegDriver.Create("Ada") };
        var page = Booked(booking);

        await page.On("form").Submit("""{"form":{}}""");

        Assert.Equal("7", page.Find("#company").Attribute("value"));
        Assert.Equal(1, booking.Saves);
    }

    private static Page Drawn(Leg leg) =>
        Page.Render(() => Form.Model(leg).OnSubmit(_ => leg.Saves++)[
            Input.Bind(() => leg.Start).Id("start").Blur(),
            Validation.Message.Template(messages => P.Class("start")[messages[0]]).For(() => leg.Start),
            Input.Bind(() => leg.End).Id("end").Blur(),
            Validation.Message.Template(messages => P.Class("end")[messages[0]]).For(() => leg.End),
            Validation.Summary
        ]);

    private static Page Booked(Booking booking) =>
        Page.Render(() => Form.Model(booking).OnSubmit(_ => booking.Saves++)[
            Input.Bind(() => booking.Company).Id("company"),
            Validation.Message.Template(messages => P.Class("company")[messages[0]]).For(() => booking.Company),
            Input.Bind(() => booking.Driver).Id("driver"),
            Validation.Message.Template(messages => P.Class("driver")[messages[0]]).For(() => booking.Driver)
        ]);

    private sealed class Leg : IRules
    {
        public const string Backwards = "A leg ends after it starts.";
        public const string Standing = "A leg goes somewhere.";

        public int Start { get; set; }

        public int End { get; set; }

        internal int Saves { get; set; }

        public async IAsyncEnumerable<Problem> Rules()
        {
            if (End < Start)
            {
                yield return Problem.At(End, Backwards);
            }

            if (End == Start)
            {
                yield return Problem.Whole(Standing);
            }
        }
    }

    private sealed class Booking
    {
        public BookedCompanyId Company { get; set; }

        public LegDriver Driver { get; set; } = null!;

        internal int Saves { get; set; }
    }
}
