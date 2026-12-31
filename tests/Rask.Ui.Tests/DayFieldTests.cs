using System.Globalization;
using System.Linq.Expressions;
using System.Text.Json;
using Rask.Testing;
using Rask.Values;

namespace UiTests;

public sealed class Parcel
{
    public DateOnly? Day { get; set; }

    public DateTime? Handed { get; set; }

    public TimeOnly? Opens { get; set; }

    public DateRange? Stay { get; set; }

    public Money? Price { get; set; }

    public PickupDay? Pickup { get; set; }
}

/// <summary>A day in a value object of its own.</summary>
public sealed partial record PickupDay(DateOnly Value) : Day(Value);

/// <summary>An app's own control for money, of the kit's parts.</summary>
public sealed partial class MoneyField : Component, IFormControl<Money?>
{
    public Expression<Func<Money?>>? Bind { get; set; }
    public Validator<Money?>? Validate { get; set; }
    public Callback<Money?> AfterBind { get; set; }
    public Money? Value { get; set; }
    public Callback<Money?> OnChange { get; set; }

    protected override Component? Render() =>
        Ui.InputGroup[Ui.InputGroupInput.Value(Bind!.Compile()()?.Amount.ToString(CultureInfo.InvariantCulture) ?? "").Id(FieldScope.Here?.ControlId), Ui.InputGroupAddon.InlineEnd[Ui.InputGroupText["Ft"]]];
}

public sealed partial class DayFieldTests : ComponentTest
{
    private readonly Parcel _parcel = new();

    private static Task Say(Rendered page, string field, string text) => page.On(field).Raise("change", "{\"value\":" + JsonSerializer.Serialize(text) + "}");

    [Fact]
    public async Task A_day_in_the_browsers_own_input_a_moment_and_a_time_are_inputs_of_its_own()
    {
        var page = Render(() => Div[Ui.Field.Bind(() => _parcel.Day)[Ui.Input.Type(InputType.Date)], Ui.Field.Bind(() => _parcel.Handed), Ui.Field.Bind(() => _parcel.Opens)]);

        await Say(page, "input[type=\"date\"]", "2027-01-05");
        await Say(page, "input[type=\"datetime-local\"]", "2027-01-05T10:30");
        await Say(page, "input[type=\"time\"]", "08:15");

        Assert.Equal(new DateOnly(2027, 1, 5), _parcel.Day);
        Assert.Equal("2027-01-05T10:30", Rask.Core.Forms.Binding.FormatValue(_parcel.Handed));
        Assert.Equal(new TimeOnly(8, 15), _parcel.Opens);
        Assert.Equal("ui-input", page.Find("input[type=\"date\"]").Attribute("class"));
        Assert.Equal("2027-01-05", page.Find("input[type=\"date\"]").Attribute("value"));
    }

    [Fact]
    public async Task A_value_object_of_a_day_is_one_too()
    {
        var page = Render(() => Ui.Field.Bind(() => _parcel.Pickup));

        await Say(page, "input[type=\"date\"]", "2027-01-05");

        Assert.Equal(new DateOnly(2027, 1, 5), _parcel.Pickup?.Value);
    }

    [Fact]
    public async Task A_calendar_written_in_a_field_takes_its_member()
    {
        var page = Render(() => Ui.Field.Bind(() => _parcel.Stay)[Ui.Calendar.NumberOfMonths(2)]);

        await Say(page, "input[type=\"hidden\"]", "2027-01-20/2027-02-09");

        Assert.Equal(DateRange.Create(new DateOnly(2027, 1, 20), new DateOnly(2027, 2, 9)), _parcel.Stay);
        Assert.Equal(2, page.FindAll("[role=\"grid\"]").Count);
        Assert.Equal(page.Find("label").Attribute("id"), page.Find("[data-slot=\"calendar\"]").Attribute("aria-labelledby"));
    }

    [Fact]
    public void A_control_of_the_apps_own_stands_in_a_field_with_its_label()
    {
        _parcel.Price = new Money(1500, Currency.HUF);

        var page = Render(Ui.Field.Bind(() => _parcel.Price)[MoneyField.Bind(() => _parcel.Price)]);

        Assert.Equal("1500", page.Find("input").Attribute("value"));
        Assert.Equal(page.Find("label").Attribute("for"), page.Find("input").Attribute("id"));
    }

    [Fact]
    public void Money_with_no_control_says_so_at_once()
    {
#pragma warning disable RASK390 // the build says it first; this is what a member it can't see says
        var refused = Assert.ThrowsAny<Exception>(() => Render(Ui.Field.Bind(() => _parcel.Price)));
#pragma warning restore RASK390

        Assert.Contains("[MoneyField.Bind(", refused.ToString(), StringComparison.Ordinal);
    }
}
