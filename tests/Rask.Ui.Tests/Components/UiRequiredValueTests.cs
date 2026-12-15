using Rask.Core.Forms;
using Rask.Testing;
using Rask.Values;

namespace Rask.UiTests.Components;

using static Rask.UiTests.Markup;

/// <summary>
///     Every bound value control says <see cref="Rules.Required" /> under its field when the member it is bound to must
///     be filled and is left empty — never picked, never opened, nothing ticked, emptied — at the moment its rules run,
///     and announces <c>aria-required</c>. A nullable member nobody requires stays optional.
/// </summary>
public sealed class UiRequiredValueTests
{
    private const string Typed = "#at [data-rask-segments] input[type=\"hidden\"]";

    static UiRequiredValueTests()
    {
        RaskValidation.RegisterRequiredFields(typeof(Generated), static property => property is nameof(Generated.Day) or nameof(Generated.Vehicle));
        RaskValidation.RegisterRequiredFields(typeof(Plan), static property => property is nameof(Plan.Days) or nameof(Plan.Floor));
        RaskValidation.RegisterRequiredFields(typeof(Registration), static property => property is nameof(Registration.Scan));
    }

    private static Page Drawn(object model, Func<Rask.Core.Component> control, Action saved) =>
        Acting.Render(() => Form.Model(model).OnSubmit(_ => saved())[control()]);

    [Fact]
    public async Task A_day_picker_over_a_day_that_cannot_be_empty_says_required_on_save_when_never_picked()
    {
        var trip = new Trip();
        var saves = 0;
        var page = Drawn(trip, () => Ui.DatePicker.Bind(() => trip.Leaves).Locale("en-US").Label("Leaves").Id("at"), () => saves++);

        await page.On("form").Submit();

        Assert.Equal(Rules.Required, page.TextOf("#at-error"));
        Assert.Equal(0, saves);
    }

    [Fact]
    public void A_typed_day_that_must_be_filled_says_aria_required_on_each_of_its_parts()
    {
        var trip = new Trip();

        var page = Drawn(trip, () => Ui.DatePicker.Bind(() => trip.Leaves).Locale("en-US").Label("Leaves").Id("at"), () => { });

        Assert.Equal(3, page.FindAll("[data-rask-segment][aria-required=\"true\"]").Count);
        Assert.False(page.Exists("[role=\"group\"][aria-required]"));
    }

    [Fact]
    public async Task A_day_picker_over_a_day_its_generated_model_requires_says_required_and_its_own_rule_is_not_asked()
    {
        var model = new Generated();
        var asked = 0;
        var saves = 0;
        var page = Drawn(model, () => Ui.DatePicker.Bind(() => model.Day).Locale("en-US").Label("Day").Id("at")
            .Validate(_ => { asked++; return []; }), () => saves++);

        await page.On("form").Submit();

        Assert.Equal(Rules.Required, page.TextOf("#at-error"));
        Assert.Equal(0, asked);
        Assert.Equal(0, saves);
    }

    [Fact]
    public async Task A_live_day_picker_emptied_over_a_required_day_says_required_at_once()
    {
        var model = new Generated { Day = new DateOnly(2026, 3, 1) };
        var page = Drawn(model, () => Ui.DatePicker.Bind(() => model.Day).Live().Locale("en-US").Label("Day").Id("at"), () => { });

        await page.On(Typed).Change(string.Empty);
        await Acting.Act(page);

        Assert.Null(model.Day);
        Assert.Equal(Rules.Required, page.TextOf("#at-error"));
    }

    [Fact]
    public async Task A_day_picker_over_a_nullable_day_nobody_requires_lets_the_save_through_empty()
    {
        var trip = new Optional();
        var saves = 0;
        var page = Drawn(trip, () => Ui.DatePicker.Bind(() => trip.Returns).Locale("en-US").Label("Returns").Id("at"), () => saves++);

        await page.On("form").Submit();

        Assert.Equal(string.Empty, page.TextOf("#at-error"));
        Assert.False(page.Exists("[aria-required]"));
        Assert.Equal(1, saves);
    }

    [Fact]
    public async Task A_day_and_time_pair_over_a_moment_that_cannot_be_empty_says_required_and_both_halves_say_aria_required()
    {
        var visit = new Visit();
        var page = Drawn(visit, () => Ui.DayAndTime.Bind(() => visit.At).Locale("en-US").Label("At").Id("at"), () => { });
        var announced = page.FindAll("[aria-required=\"true\"]").Count;

        await page.On("form").Submit();

        Assert.Equal(Rules.Required, page.TextOf("#at-error"));
        Assert.Equal(4, announced);
    }

    [Theory]
    [InlineData(Rask.Core.InputType.Date)]
    [InlineData(Rask.Core.InputType.DatetimeLocal)]
    public async Task A_date_input_over_a_moment_that_cannot_be_empty_says_required_on_save(Rask.Core.InputType type)
    {
        var visit = new Visit();
        var page = Drawn(visit, () => Ui.Input.Bind(() => visit.At).Type(type).Label("At").Id("at"), () => { });

        await page.On("form").Submit();

        Assert.Equal(Rules.Required, page.TextOf("#at-error"));
        Assert.True(page.Exists("input#at[aria-required=\"true\"]"));
    }

    [Fact]
    public async Task A_select_over_an_id_its_generated_model_requires_says_required_when_nothing_was_chosen()
    {
        var model = new Generated();
        var page = Drawn(model, () => Ui.Select.Bind(() => model.Vehicle).Listbox.Label("Vehicle").Id("at")[
            Ui.SelectOption.Value((int?)1)["Truck"], Ui.SelectOption.Value((int?)2)["Van"]], () => { });

        await page.On("form").Submit();

        Assert.Equal(Rules.Required, page.TextOf("#at-error"));
        Assert.True(page.Exists("[aria-required=\"true\"]"));
    }

    [Fact]
    public async Task A_checkbox_group_over_a_required_list_says_required_when_nothing_is_ticked()
    {
        var plan = new Plan();
        var saves = 0;
        var page = Drawn(plan, () => Ui.CheckboxGroup.Bind(() => plan.Days).Label("Days").Id("at")[
            Ui.Checkbox.Value(1).Label("Monday"), Ui.Checkbox.Value(2).Label("Tuesday")], () => saves++);

        await page.On("form").Submit();

        Assert.Equal(Rules.Required, page.TextOf("#at-error"));
        Assert.Equal(0, saves);
    }

    [Fact]
    public void A_field_over_a_required_file_says_aria_required_on_its_upload()
    {
        var registration = new Registration();

        var page = Drawn(registration, () => Ui.Field.Bind(() => registration.Scan).Label("Scan"), () => { });

        Assert.True(page.Exists("input[type=\"file\"][aria-required=\"true\"]"));
    }

    [Fact]
    public async Task A_number_cleared_over_a_whole_number_keeps_it_and_says_required()
    {
        var plan = new Plan { Floor = 3 };
        var page = Drawn(plan, () => Ui.Input.Bind(() => plan.Floor).Label("Floor").Id("at"), () => { });

        await page.On("input#at").Change(string.Empty);
        await page.On("form").Submit();

        Assert.Equal(3, plan.Floor);
        Assert.Equal(Rules.Required, page.TextOf("#at-error"));
    }

    private sealed class Trip
    {
        public DateOnly Leaves { get; set; }
    }

    private sealed class Optional
    {
        public DateOnly? Returns { get; set; }
    }

    private sealed class Visit
    {
        public DateTime At { get; set; }
    }

    // What a generated form model holds: a parameter that is not nullable, held nullable and registered required.
    private sealed class Generated
    {
        public DateOnly? Day { get; set; }

        public int? Vehicle { get; set; }
    }

    // What a generated form model registers: a day must be ticked, and the floor is required by its type.
    private sealed class Plan
    {
        public List<int> Days { get; set; } = [];

        public int Floor { get; set; }
    }

    // What a generated form model registers: the scan must be given.
    private sealed class Registration
    {
        public Upload? Scan { get; set; }
    }
}
