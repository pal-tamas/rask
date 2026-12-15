using Rask.Values;
using Text = Rask.Values.Text;

#pragma warning disable RASK014 // test-defined Component subclasses have no generated factories

namespace Rask.Core.Tests.Forms;

using static Rask.Markup;

/// <summary>The company a leg is booked for: a typed id a hand-written model holds as it is.</summary>
/// <param name="Value">The number the store gave it.</param>
public readonly partial record struct BookedCompanyId(int Value);

/// <summary>A booking's reference: a typed id over a Guid, unset at <see cref="Guid.Empty" />.</summary>
/// <param name="Value">The Guid the store gave it.</param>
public readonly partial record struct BookingRefId(Guid Value);

/// <summary>A trip a booking belongs to: a typed id over a long.</summary>
/// <param name="Value">The number the store gave it.</param>
public readonly partial record struct BookedTripId(long Value);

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

        var page = Rendered.Render(() => Form.Model(booking)[Input.Bind(() => booking.Company).Id("company")]);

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

    [Fact]
    public async Task A_committed_field_does_not_show_what_the_rules_say_about_another_field()
    {
        var leg = new Leg { Start = 10, End = 50 };
        var page = Drawn(leg);

        await page.On("#start").Change("90");

        Assert.False(page.Exists("p.end"));
        Assert.False(page.Exists("p.start"));
    }

    [Fact]
    public async Task A_rule_put_right_lets_the_next_submit_through_and_its_message_goes()
    {
        var leg = new Leg { Start = 50, End = 10 };
        var page = Drawn(leg);
        await page.On("form").Submit("""{"form":{}}""");

        await page.On("#end").Change("60");
        await page.On("form").Submit("""{"form":{}}""");

        Assert.False(page.Exists("p.end"));
        Assert.Equal(1, leg.Saves);
    }

    [Fact]
    public async Task Every_problem_is_said_at_once_each_under_its_own_member()
    {
        var trip = new Trip { Name = "", Stops = [new Stop { Km = 10 }, new Stop { Km = 5 }] };
        var page = Rendered.Render(() => Form.Model(trip).OnSubmit(_ => trip.Saves++)[
            Input.Bind(() => trip.Name).Id("name"),
            Validation.Message.Template(messages => P.Class("name")[messages[0]]).For(() => trip.Name),
            Input.Bind(() => trip.Stops[0].Km).Id("km0"),
            Validation.Message.Template(messages => P.Class("km0")[messages[0]]).For(() => trip.Stops[0].Km),
            Input.Bind(() => trip.Stops[1].Km).Id("km1"),
            Validation.Message.Template(messages => P.Class("km1")[messages[0]]).For(() => trip.Stops[1].Km)
        ]);

        await page.On("form").Submit("""{"form":{}}""");

        Assert.Equal(Trip.Unnamed, page.TextOf("p.name"));
        Assert.Equal(Trip.Backwards, page.TextOf("p.km1"));
        Assert.False(page.Exists("p.km0"));
        Assert.Equal(0, trip.Saves);
    }

    [Fact]
    public async Task A_conditional_problem_is_said_only_while_its_condition_holds()
    {
        var trip = new Trip { Name = "Coast", Stops = [new Stop { Km = 1 }, new Stop { Km = 2 }] };
        var page = Rendered.Render(() => Form.Model(trip).OnSubmit(_ => trip.Saves++)[Validation.Summary.Template(entries => Ul[entries.Select((e, i) => Li.Key(i)[e.Message])])]);

        await page.On("form").Submit("""{"form":{}}""");
        trip.Stops.Add(new Stop { Km = 3 });
        trip.Stops.Add(new Stop { Km = 4 });
        await page.On("form").Submit("""{"form":{}}""");

        page.Shows(Trip.TooLong);
        Assert.Equal(1, trip.Saves);
    }

    [Fact]
    public void A_typed_id_over_a_guid_starts_unset_at_the_empty_guid()
    {
        var booking = new Reference();

        var page = Rendered.Render(() => Form.Model(booking)[Input.Bind(() => booking.Ref).Id("ref")]);

        Assert.Equal(string.Empty, page.Find("#ref").Attribute("value") ?? string.Empty);
        Assert.Equal("true", page.Find("#ref").Attribute("aria-required"));
    }

    [Fact]
    public async Task A_typed_id_over_a_long_at_zero_is_refused_as_required()
    {
        var booking = new Reference { Ref = new BookingRefId(Guid.NewGuid()) };
        var page = Rendered.Render(() => Form.Model(booking).OnSubmit(_ => booking.Saves++)[
            Input.Bind(() => booking.Trip).Id("trip"),
            Validation.Message.Template(messages => P.Class("trip")[messages[0]]).For(() => booking.Trip)
        ]);

        await page.On("form").Submit("""{"form":{}}""");

        Assert.Equal(Rask.Rules.Required, page.TextOf("p.trip"));
        Assert.Equal(0, booking.Saves);
    }

    [Fact]
    public async Task A_typed_id_held_with_a_question_mark_may_stay_empty()
    {
        var booking = new Reference { Ref = new BookingRefId(Guid.NewGuid()), Trip = new BookedTripId(3) };
        var page = Rendered.Render(() => Form.Model(booking).OnSubmit(_ => booking.Saves++)[
            Input.Bind(() => booking.Company).Id("company")
        ]);
        var announced = page.Find("#company").Attribute("aria-required");

        await page.On("form").Submit("""{"form":{}}""");

        Assert.Null(announced);
        Assert.Equal(1, booking.Saves);
    }

    [Fact]
    public async Task Rules_that_throw_on_submit_say_validation_could_not_be_completed_and_never_submit()
    {
        var leg = new Leg { Start = 10, End = 50, Unaskable = true };
        var page = Drawn(leg);

        await page.On("form").Submit("""{"form":{}}""");

        page.Shows("Validation could not be completed.");
        Assert.Equal(0, leg.Saves);
    }

    [Fact]
    public async Task Rules_that_throw_as_a_field_is_committed_say_so_under_that_field()
    {
        var leg = new Leg { Start = 10, End = 50, Unaskable = true };
        var page = Drawn(leg);

        await page.On("#end").Change("60");

        Assert.Equal("Validation could not be completed.", page.TextOf("p.end"));
    }

    private static Rendered Drawn(Leg leg) =>
        Rendered.Render(() => Form.Model(leg).OnSubmit(_ => leg.Saves++)[
            Input.Bind(() => leg.Start).Id("start").Blur(),
            Validation.Message.Template(messages => P.Class("start")[messages[0]]).For(() => leg.Start),
            Input.Bind(() => leg.End).Id("end").Blur(),
            Validation.Message.Template(messages => P.Class("end")[messages[0]]).For(() => leg.End),
            Validation.Summary.Template(entries => Ul[entries.Select((e, i) => Li.Key(i)[e.Message])])
        ]);

    private static Rendered Booked(Booking booking) =>
        Rendered.Render(() => Form.Model(booking).OnSubmit(_ => booking.Saves++)[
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

        internal bool Unaskable { get; set; }

        public async IAsyncEnumerable<Problem> Rules()
        {
            if (Unaskable)
            {
                throw new InvalidOperationException("The rules could not reach the store.");
            }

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

    private sealed class Trip : IRules
    {
        public const string Unnamed = "A trip has a name.";
        public const string Backwards = "A stop is further than the one before it.";
        public const string TooLong = "A trip has at most three stops.";

        public string Name { get; set; } = "";

        public List<Stop> Stops { get; set; } = [];

        internal int Saves { get; set; }

        public async IAsyncEnumerable<Problem> Rules()
        {
            if (string.IsNullOrWhiteSpace(Name))
            {
                yield return Problem.At(Name, Unnamed);
            }

            for (var i = 1; i < Stops.Count; i++)
            {
                if (Stops[i].Km < Stops[i - 1].Km)
                {
                    var at = i;
                    yield return Problem.At(() => Stops[at].Km, Backwards);
                }
            }

            yield return Problem.When(() => Stops.Count > 3, TooLong);
        }
    }

    private sealed class Stop
    {
        public int Km { get; set; }
    }

    private sealed class Reference
    {
        public BookingRefId Ref { get; set; }

        public BookedTripId Trip { get; set; }

        public BookedCompanyId? Company { get; set; }

        internal int Saves { get; set; }
    }
}
