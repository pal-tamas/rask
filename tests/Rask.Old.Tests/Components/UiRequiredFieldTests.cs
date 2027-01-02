using Rask.Core.Forms;
using Rask.OldTests.Flux;
using Rask.Testing;

namespace Rask.OldTests.Components;

using static Rask.Markup;

/// <summary>
///     A kit control bound to a field that must be filled says <c>aria-required</c>, on the element that carries
///     its other <c>aria-*</c>, whether the model's type registered the field or the member's own type cannot be left empty.
/// </summary>
public partial class UiRequiredFieldTests
{
    static UiRequiredFieldTests()
    {
        RaskValidation.RegisterRequiredFields(typeof(Trip), Trip.IsRequired);
        RaskValidation.RegisterRequiredFields(typeof(Place), Place.IsRequired);
        RaskValidation.RegisterOptionalFields(typeof(Booking), Booking.IsOptional);
    }

    [Fact]
    public void One_value_object_type_is_required_in_the_slot_that_must_be_there_and_not_in_the_one_that_may_be_absent()
    {
        var booking = new Booking { Billing = new Place() };

        var page = Rendered.Render(() => Div[
            Ui.Input.Bind(() => booking.Shipping.Street).Label("Ship to").Id("ship"),
            Ui.Input.Bind(() => booking.Billing!.Street).Label("Bill to").Id("bill")
        ]);

        // The same control, bound to the same property of the same type: the slot it sits in decides.
        Assert.True(page.Exists("input#ship[aria-required=\"true\"]"));
        Assert.True(page.Exists("input#bill"));
        Assert.False(page.Exists("input#bill[aria-required]"));
        Assert.Single(page.FindAll("[aria-required]"));
    }

    [Fact]
    public void A_text_input_says_aria_required_once_for_a_field_its_models_type_registered()
    {
        var trip = new Trip();

        var page = Rendered.Render(() => Ui.Input.Bind(() => trip.Name).Label("Name").Id("name"));

        Assert.True(page.Exists("input#name[aria-required=\"true\"]"));
        Assert.Single(page.FindAll("[aria-required]"));
        Assert.False(page.Exists("[required]"));
    }

    [Fact]
    public void A_textarea_says_aria_required_for_a_field_its_models_type_registered()
    {
        var trip = new Trip();

        var page = Rendered.Render(() => Ui.Textarea.Bind(() => trip.Name).Label("Name").Id("name"));

        Assert.True(page.Exists("textarea#name[aria-required=\"true\"]"));
        Assert.Single(page.FindAll("[aria-required]"));
    }

    [Fact]
    public void A_native_select_says_aria_required_for_a_field_its_models_type_registered()
    {
        var trip = new Trip();

        var page = Rendered.Render(() => Ui.Select.Bind(() => trip.Country).Label("Country").Id("country")[Countries()]);

        Assert.True(page.Exists("select#country[aria-required=\"true\"]"));
        Assert.Single(page.FindAll("[aria-required]"));
    }

    [Fact]
    public void A_listbox_select_says_aria_required_on_its_trigger_for_a_field_its_models_type_registered()
    {
        var trip = new Trip();

        var page = Rendered.Render(() =>
            Ui.Select.Bind(() => trip.Country).Variant(Ui.SelectVariant.Listbox).Label("Country").Id("country")[Countries()]);

        Assert.True(page.Exists("#country[aria-required=\"true\"]"));
        Assert.Single(page.FindAll("[aria-required]"));
    }

    [Fact]
    public void A_date_picker_says_aria_required_on_its_trigger_for_a_field_its_models_type_registered()
    {
        var trip = new Trip();

        var page = Rendered.Render(() =>
            Ui.DatePicker.Bind(() => trip.Leaves).Type(Ui.DatePickerType.Button).Locale("en-US").On(new DateOnly(2026, 10, 9)).Label("Leaves").Id("leaves"));

        Assert.True(page.Exists("#leaves[role=\"combobox\"][aria-required=\"true\"]"));
        Assert.Single(page.FindAll("[aria-required]"));
    }

    [Fact]
    public void A_time_picker_a_checkbox_and_a_radio_group_say_aria_required_for_a_registered_field()
    {
        var trip = new Trip();

        var page = Rendered.Render(() => Div[
            Ui.TimePicker.Bind(() => trip.At).Locale("en-US").Label("At").Id("at"),
            Ui.Checkbox.Bind(() => trip.Agreed).Label("I agree").Id("agreed"),
            Ui.RadioGroup.Bind(() => trip.Country).Label("Country").Id("plan")[
                Ui.Radio.Value("hu").Label("Hungary"),
                Ui.Radio.Value("gb").Label("United Kingdom")
            ]
        ]);

        Assert.True(page.Exists("#at[aria-required=\"true\"]"));
        Assert.True(page.Exists("#agreed[aria-required=\"true\"]"));
        Assert.True(page.Exists("#plan[role=\"radiogroup\"][aria-required=\"true\"]"));
        Assert.Equal(3, page.FindAll("[aria-required]").Count);
    }

    [Fact]
    public void A_control_says_aria_required_for_a_member_its_type_requires_on_a_model_nothing_registered_for()
    {
        var stay = new Stay();

        var page = Rendered.Render(() => Div[
            Ui.Input.Bind(() => stay.Nights).Label("Nights").Id("nights"),
            Ui.Input.Bind(() => stay.Guests).Label("Guests").Id("guests")
        ]);

        Assert.True(page.Exists("input#nights[aria-required=\"true\"]"));
        Assert.False(page.Exists("input#guests[aria-required]"));
    }

    [Fact]
    public void No_control_says_aria_required_for_a_field_nobody_registered()
    {
        var trip = new Trip();

        var page = Rendered.Render(() => Div[
            Ui.Input.Bind(() => trip.Notes).Label("Notes"),
            Ui.Textarea.Bind(() => trip.Notes).Id("more"),
            Ui.Select.Bind(() => trip.Seat).Label("Seat")[Countries()],
            Ui.Select.Bind(() => trip.Seat).Variant(Ui.SelectVariant.Listbox).Id("seat")[Countries()],
            Ui.DatePicker.Bind(() => trip.Returns).Locale("en-US").On(new DateOnly(2026, 10, 9)).Label("Returns")
        ]);

        Assert.Empty(page.FindAll("[aria-required]"));
    }

    [Fact]
    public void A_slider_says_no_aria_required_because_its_role_has_none()
    {
        var trip = new Trip();

        var page = Rendered.Render(() => Ui.Slider.Bind(() => trip.Bags));

        Assert.Empty(page.FindAll("[aria-required]"));
    }

    private static Rask.Core.Component[] Countries() =>
    [
        Ui.SelectOption.Value("hu")["Hungary"],
        Ui.SelectOption.Value("gb")["United Kingdom"],
    ];

    // What a generator emits for a value object held both ways: the type says which of its fields must be filled,
    // and the model that holds it says which property may be left wholly empty.
    private sealed class Booking
    {
        public Place Shipping { get; set; } = new();

        public Place? Billing { get; set; }

        internal static bool IsOptional(string property) => property is nameof(Billing);
    }

    private sealed class Place
    {
        public string Street { get; set; } = "";

        internal static bool IsRequired(string property) => property is nameof(Street);
    }

    // A model written by hand that registers nothing: a number held without `?` is required by its type.
    private sealed class Stay
    {
        public int Nights { get; set; } = 1;

        public int? Guests { get; set; }
    }

    // What a generator emits for a model: required is said by the type, with no attribute on the member.
    private sealed class Trip
    {
        public string Name { get; set; } = "Ada";
        public string Country { get; set; } = "hu";
        public DateOnly Leaves { get; set; } = new(2026, 10, 20);
        public TimeOnly At { get; set; } = new(9, 30);
        public bool Agreed { get; set; }
        public int Bags { get; set; } = 1;

        public string Notes { get; set; } = "";
        public string Seat { get; set; } = "hu";
        public DateOnly Returns { get; set; } = new(2026, 10, 27);

        internal static bool IsRequired(string property) =>
            property is nameof(Name) or nameof(Country) or nameof(Leaves) or nameof(At) or nameof(Agreed) or nameof(Bags);
    }
}
