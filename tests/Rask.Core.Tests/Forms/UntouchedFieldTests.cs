using Rask.Core.Forms;
using Rask.Wire;

#pragma warning disable RASK014 // test-defined Component subclasses have no generated factories

namespace Rask.Core.Tests.Forms;

using static Rask.Markup;

/// <summary>
///     A form over an entry's request, whose dry run answers for the whole request as any field is left: a field the reader
///     has been to says what is wrong with it, one they have not been to waits until it is left or the form is submitted.
/// </summary>
public sealed class UntouchedFieldTests
{
    private const string Required = "This field is required.";
    private const string Backwards = "It ends before it starts.";
    private const string Closed = "The period is closed.";

    static UntouchedFieldTests() => RaskValidation.RegisterStoreRules(typeof(Booking), static _ => BookingRules.Instance);

    [Fact]
    public async Task Leaving_the_first_field_says_nothing_of_the_ones_nobody_has_been_to()
    {
        var page = Drawn(new Booking());

        await page.On("#name").Change("Ada");

        Assert.Empty(Invalid(page));
        Assert.Empty(Summary(page));
    }

    [Fact]
    public async Task A_submit_says_everything_and_counts_what_it_marks()
    {
        var booking = new Booking();
        var page = Drawn(booking);
        await page.On("#name").Change("Ada");

        await page.On("form").Submit();

        Assert.Equal(["city", "zip", "number-0", "kind"], Invalid(page));
        Assert.Equal(4, Summary(page).Count);
        Assert.Equal(0, booking.Saves);
    }

    [Fact]
    public async Task What_the_submit_said_goes_as_each_field_is_filled_and_the_rest_stays_said()
    {
        var page = Drawn(new Booking());
        await page.On("form").Submit();

        await page.On("#name").Change("Ada");
        await page.On("#city").Change("Győr");

        Assert.Equal(["zip", "number-0", "kind"], Invalid(page));
    }

    [Fact]
    public async Task A_field_filled_and_cleared_again_is_required_and_no_other_is()
    {
        var page = Drawn(new Booking());

        await page.On("#name").Change("Ada");
        await page.On("#name").Change("");

        Assert.Equal(["name"], Invalid(page));
        Assert.Equal([Required], Summary(page));
    }

    [Fact]
    public async Task A_member_of_a_group_is_told_of_itself_and_not_of_the_one_beside_it()
    {
        var page = Drawn(new Booking());

        await page.On("#city").Change("Győr");
        var afterTheCity = Invalid(page);
        await page.On("#zip").Change("90");
        await page.On("#zip").Change("");

        Assert.Empty(afterTheCity);
        Assert.Equal(["zip"], Invalid(page));
    }

    [Fact]
    public async Task A_row_just_added_says_nothing_while_the_rows_the_reader_filled_do()
    {
        var booking = new Booking();
        var page = Drawn(booking);
        await page.On("#number-0").Change("1");
        await page.On("#number-0").Change("");

        booking.Lines.Add(new Line());
        page.Render();
        await page.On("#name").Change("Ada");

        Assert.Equal(["number-0"], Invalid(page));
    }

    [Fact]
    public async Task A_row_added_after_a_refused_submit_waits_as_well_and_the_next_submit_says_it()
    {
        var booking = new Booking();
        var page = Drawn(booking);
        await page.On("form").Submit();
        booking.Lines.Add(new Line());
        page.Render();

        await page.On("#name").Change("Ada");
        var asLeft = Invalid(page);
        await page.On("form").Submit();

        Assert.Equal(["city", "zip", "number-0", "kind"], asLeft);
        Assert.Equal(["city", "zip", "number-0", "number-1", "kind"], Invalid(page));
    }

    [Fact]
    public async Task A_rule_over_two_fields_stands_under_the_one_left_until_the_other_is_left_too()
    {
        var page = Drawn(new Booking { From = "2", To = "3" });

        await page.On("#to").Change("1");
        var one = Invalid(page);
        await page.On("#from").Change("4");
        var both = Invalid(page);
        await page.On("#from").Change("0");

        Assert.Equal(["to"], one);
        Assert.Equal(["from", "to"], both);
        Assert.Empty(Invalid(page));
    }

    // Held back or not, it is one failure over both: correcting the field it did not show under takes it off the other.
    [Fact]
    public async Task Correcting_the_field_a_rule_waited_on_takes_it_off_the_field_it_was_said_under()
    {
        var page = Drawn(new Booking { From = "2", To = "3" });
        await page.On("#to").Change("1");

        await page.On("#from").Change("1");
        await page.On("#to").Change("1");

        Assert.Empty(Invalid(page));
        Assert.Empty(Summary(page));
    }

    [Fact]
    public async Task A_rule_about_a_field_nobody_has_been_to_is_said_under_the_one_left_that_it_marks()
    {
        var booking = new Booking { Kind = "van", Taken = true };
        var page = Drawn(booking);

        await page.On("#to").Change("5");
        var asLeft = (Invalid(page), Summary(page));
        await page.On("form").Submit();

        Assert.Equal(["to"], asLeft.Item1);
        Assert.Equal(["The van is taken then."], asLeft.Item2);
        Assert.Contains("kind", Invalid(page));
    }

    [Fact]
    public async Task A_picked_select_and_a_ticked_box_have_been_to()
    {
        var booking = new Booking { Kind = "van" };
        var page = Drawn(booking);

        await page.On("#kind").Change("");
        var picked = Invalid(page);
        booking.BoxRefused = true;
        await page.On("#urgent").Change("true");

        Assert.Equal(["kind"], picked);
        Assert.Equal(["kind", "urgent"], Invalid(page));
    }

    [Fact]
    public async Task A_refusal_of_the_whole_record_is_the_forms_own_message_as_a_field_is_left()
    {
        var page = Drawn(new Booking { IsClosed = true });

        await page.On("#name").Change("Ada");

        Assert.Equal([Closed], Summary(page));
        Assert.Empty(Invalid(page));
    }

    [Fact]
    public async Task A_rule_about_a_member_no_field_shows_waits_for_the_submit_unless_the_reader_has_been_in_it()
    {
        var booking = new Booking { FewLines = true };
        var page = Drawn(booking);

        await page.On("#name").Change("Ada");
        var untouched = Summary(page);
        await page.On("#number-0").Change("1");

        Assert.Empty(untouched);
        Assert.Equal(["Two lines at least."], Summary(page));
    }

    // A row's picker has no rule of its own on the page: told only once the form's own rules passed, it came at the second submit.
    [Fact]
    public async Task What_was_held_back_is_said_at_the_first_submit_beside_what_the_forms_own_rules_refuse()
    {
        var booking = new Booking();
        var page = Drawn(booking, name => name.Length < 3 ? ["Too short."] : []);
        await page.On("#name").Change("Al");
        var own = Summary(page);
        await page.On("form").Submit();
        var refused = Invalid(page);
        await page.On("#name").Change("Ada");

        Assert.Equal(["Too short."], own);
        Assert.Equal(["name", "city", "zip", "number-0", "kind"], refused);
        Assert.Equal(["city", "zip", "number-0", "kind"], Invalid(page));
    }

    [Fact]
    public async Task A_field_its_own_rule_refuses_is_told_once_and_a_refusal_of_the_whole_waits_for_the_rules_to_pass()
    {
        var page = Drawn(new Booking(), static name => name.Length < 3 ? ["Too short."] : []);
        var closed = Drawn(new Booking { IsClosed = true }, static name => name.Length < 3 ? ["Too short."] : []);

        await page.On("form").Submit();
        await closed.On("form").Submit();
        var refused = Summary(closed);
        await closed.On("#name").Change("Ada");
        await closed.On("form").Submit();

        Assert.Equal(["Too short.", Required, Required, Required, Required], Summary(page));
        Assert.Equal(["Too short."], refused);
        Assert.Equal([Closed], Summary(closed));
    }

    [Fact]
    public async Task A_submit_asks_the_entry_once_whether_the_forms_own_rules_refuse_it_or_not()
    {
        var (refused, passed) = (new Booking(), new Booking());
        var byOwn = Drawn(refused, static name => name.Length < 3 ? ["Too short."] : []);
        var byEntry = Drawn(passed);

        await byOwn.On("form").Submit();
        await byEntry.On("form").Submit();

        Assert.Equal([null], refused.Asked);
        Assert.Equal([null], passed.Asked);
    }

    // The name is refused by its own rule and by the entry, in other words: the first sentence stands, alone.
    [Fact]
    public async Task A_field_its_own_rule_refuses_says_one_sentence_as_another_is_left_and_at_the_submit()
    {
        var page = Drawn(new Booking(), static name => name.Length < 3 ? ["Too short."] : []);
        await page.On("#name").Change("Al");
        await page.On("#name").Change("");

        await page.On("#city").Change("Győr");
        var asLeft = Summary(page);
        await page.On("form").Submit();

        Assert.Equal(["Too short."], asLeft);
        Assert.Equal(["name", "zip", "number-0", "kind"], Invalid(page));
        Assert.Equal(4, Summary(page).Count);
    }

    // The mark went at the third render after it was made, with the field as wrong as before.
    [Fact]
    public async Task The_invalid_and_the_required_mark_stay_for_as_many_renders_as_the_field_is_so()
    {
        var berth = new Berth();
        var page = Rendered.Render(() => Form.Model(berth)[
            Input.Bind(() => berth.Name).Id("name").Validate(static name => name.Length < 3 ? ["Too short."] : []),
            Input.Bind(() => berth.Floor).Id("floor")
        ]);
        var drawn = new List<(int Required, int Invalid)>();
        await page.On("form").Submit();

        for (var i = 0; i < 5; i++)
        {
            page.Render();
            drawn.Add((page.FindAll("#floor[aria-required=\"true\"]").Count, page.FindAll("#name[aria-invalid=\"true\"]").Count));
        }

        await page.On("#name").Change("North");
        page.Render();

        Assert.All(drawn, static marks => Assert.Equal((1, 1), marks));
        Assert.Empty(page.FindAll("[aria-invalid]"));
    }

    private static Rendered Drawn(Booking booking, Func<string, IEnumerable<string>>? own = null) =>
        Rendered.Render(() => Form.Model(booking).OnSubmit(_ => booking.Saves++)[
            Input.Bind(() => booking.Name).Id("name").Validate(name => own?.Invoke(name) ?? []),
            Input.Bind(() => booking.Address.City).Id("city"),
            Input.Bind(() => booking.Address.Zip).Id("zip"),
            Div[booking.Lines.Select((line, at) => (Component)Div.Key(at)[Input.Bind(() => line.Number).Id($"number-{at}")])],
            Select.Bind(() => booking.Kind).Id("kind")[Option.Value("")["none"], Option.Value("van")["Van"]],
            Input.Bind(() => booking.Urgent).Id("urgent"),
            Input.Bind(() => booking.From).Id("from"),
            Input.Bind(() => booking.To).Id("to"),
            Validation.Summary.Template(entries => Ul.Id("summary")[entries.Select((entry, at) => (Component)Li.Key(at)[entry.Message])])
        ]);

    private static string?[] Invalid(Rendered page) => [.. page.FindAll("[aria-invalid=\"true\"]").Select(static field => field.Id)];

    private static List<string> Summary(Rendered page) => [.. page.FindAll("#summary li").Select(static said => said.Text)];

    // Stands where a generated request does: its dry run is asked about one field and answers for all of it.
    private sealed class Booking : IUnsetMembers
    {
        public string Name { get; set; } = "";

        public Address Address { get; set; } = new();

        public List<Line> Lines { get; set; } = [new()];

        public string Kind { get; set; } = "";

        public bool Urgent { get; set; }

        public string From { get; set; } = "1";

        public string To { get; set; } = "2";

        internal bool Taken { get; init; }

        internal bool IsClosed { get; init; }

        internal bool FewLines { get; init; }

        internal bool BoxRefused { get; set; }

        internal int Saves { get; set; }

        internal List<string?> Asked { get; } = [];

        public bool IsUnset(string member) => false;
    }

    private sealed class Berth
    {
        public string Name { get; set; } = "";

        public int Floor { get; set; }
    }

    private sealed class Address
    {
        public string City { get; set; } = "";

        public string Zip { get; set; } = "";
    }

    private sealed class Line
    {
        public string Number { get; set; } = "";
    }

    private sealed class BookingRules : IStoreRules
    {
        internal static readonly BookingRules Instance = new();

        public ValueTask<IReadOnlyList<FieldFailure>> Check(object model, string? field, CancellationToken cancellationToken)
        {
            var booking = (Booking)model;
            booking.Asked.Add(field);
            return new([.. Refused(booking)]);
        }

        private static IEnumerable<FieldFailure> Refused(Booking booking)
        {
            if (booking.IsClosed)
            {
                return [new FieldFailure(Closed, [])];
            }

            List<(bool Is, FieldFailure Failure)> rules =
            [
                (booking.Name.Length == 0, new(Required, ["Name"])),
                (booking.Address.City.Length == 0, new(Required, ["Address.City"])),
                (booking.Address.Zip.Length == 0, new(Required, ["Address.Zip"])),
                .. booking.Lines.Select(static (line, at) => (line.Number.Length == 0, new FieldFailure(Required, [$"Lines[{at}].Number"]))),
                (booking.Kind.Length == 0, new(Required, ["Kind"])),
                (string.CompareOrdinal(booking.To, booking.From) < 0, new(Backwards, ["From", "To"])),
                (booking.Taken, new("The van is taken then.", ["Kind"], ["From", "To"])),
                (booking.FewLines && booking.Lines.Count < 2, new("Two lines at least.", ["Lines"])),
                (booking.BoxRefused && booking.Urgent, new("Nothing is urgent.", ["Urgent"])),
            ];
            return rules.Where(static rule => rule.Is).Select(static rule => rule.Failure);
        }
    }
}
