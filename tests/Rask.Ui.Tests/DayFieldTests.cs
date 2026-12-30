using System.Globalization;
using System.Text.Json;
using Rask.Testing;
using Rask.Values;

namespace UiTests;

public sealed class Parcel
{
    public DateOnly? Day { get; set; }

    [System.ComponentModel.DataAnnotations.Required]
    public DateOnly? Due { get; set; } = new(2027, 1, 5);

    public DateOnly Set { get; set; } = new(2027, 1, 5);

    public DateTime? Handed { get; set; }

    public TimeOnly? Opens { get; set; }

    public DateRange? Stay { get; set; }

    public PickupDay? Pickup { get; set; }
}

/// <summary>A day in a value object of its own.</summary>
public sealed partial record PickupDay(DateOnly Value) : Day(Value);

public sealed partial class DayFieldTests : ComponentTest
{
    private const string Typed = "input[data-rask-day-typed]";
    private const string Calendar = "[data-slot=\"calendar\"] input[type=\"hidden\"]";

    private readonly Parcel _parcel = new();

    private static async Task In(string culture, Func<Task> test)
    {
        var before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            await test();
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    private static Task Say(Rendered page, string field, string text) => page.On(field).Raise("change", "{\"value\":" + JsonSerializer.Serialize(text) + "}");

    [Theory]
    [InlineData("2027. 01. 05.")]
    [InlineData("2027.01.05")]
    [InlineData("2027-01-05")]
    [InlineData("20270105")]
    public Task A_day_is_typed_as_its_reader_writes_one(string text) => In("hu-HU", async () =>
    {
        var page = Render(() => Ui.Field.Bind(() => _parcel.Day));

        await Say(page, Typed, text);

        Assert.Equal(new DateOnly(2027, 1, 5), _parcel.Day);
        Assert.Equal("2027. 01. 05.", page.Find(Typed).Attribute("value"));
        Assert.Contains("data-date=\"2027-01-05\"", page.Html, StringComparison.Ordinal);
    });

    [Fact]
    public Task A_text_that_is_no_day_is_said_under_the_field_and_the_day_stays() => In("hu-HU", async () =>
    {
        _parcel.Day = new DateOnly(2027, 1, 5);
        var page = Render(() => Ui.Field.Bind(() => _parcel.Day));

        await Say(page, Typed, "2027. 02. 30.");

        Assert.Equal(new DateOnly(2027, 1, 5), _parcel.Day);
        Assert.Contains("role=\"alert\"", page.Html, StringComparison.Ordinal);
        Assert.Equal("true", page.Find(Typed).Attribute("aria-invalid"));
    });

    [Fact]
    public async Task Emptied_is_no_day_and_a_required_one_is_asked_for()
    {
        _parcel.Day = new DateOnly(2027, 1, 5);
        var page = Render(() => Div[Ui.Field.Id("a")[Ui.Input.Bind(() => _parcel.Day)], Ui.Field.Id("b")[Ui.Input.Bind(() => _parcel.Set)]]);

        await Say(page, "#a " + Typed, "");
        await Say(page, "#b " + Typed, "");

        Assert.Null(_parcel.Day);
        Assert.Equal(new DateOnly(2027, 1, 5), _parcel.Set);
    }

    [Fact]
    public Task A_day_picked_stands_in_the_field_as_text() => In("hu-HU", async () =>
    {
        var page = Render(() => Ui.Field.Bind(() => _parcel.Day));

        await Say(page, Calendar, "2027-03-09");

        Assert.Equal(new DateOnly(2027, 3, 9), _parcel.Day);
        Assert.Equal("2027. 03. 09.", page.Find(Typed).Attribute("value"));
    });

    [Fact]
    public Task A_moment_is_a_day_and_a_time_in_either_order() => In("hu-HU", async () =>
    {
        var page = Render(() => Ui.Field.Bind(() => _parcel.Handed));

        await Say(page, "input[type=\"time\"]", "10:30");
        var alone = _parcel.Handed;
        await Say(page, Typed, "2027.01.05");
        var together = Said();
        await Say(page, "input[type=\"time\"]", "11:45");

        Assert.Null(alone);
        Assert.Equal("2027-01-05T10:30", together);
        Assert.Equal("2027-01-05T11:45", Said());
        string Said() => Rask.Core.Forms.Binding.FormatValue(_parcel.Handed);
    });

    [Fact]
    public Task A_time_with_no_day_is_said() => In("hu-HU", async () =>
    {
        var page = Render(() => Ui.Field.Bind(() => _parcel.Handed));

        await Say(page, "input[type=\"time\"]", "10:30");

        Assert.Contains("role=\"alert\"", page.Html, StringComparison.Ordinal);
    });

    [Fact]
    public Task A_value_object_of_a_day_is_typed_and_picked_too() => In("hu-HU", async () =>
    {
        var page = Render(() => Ui.Field.Bind(() => _parcel.Pickup));

        await Say(page, Typed, "2027.01.05");
        var typed = _parcel.Pickup;
        await Say(page, Calendar, "2027-03-09");

        Assert.Equal(new DateOnly(2027, 1, 5), typed?.Value);
        Assert.Equal(new DateOnly(2027, 3, 9), _parcel.Pickup?.Value);
    });

    [Fact]
    public async Task The_button_takes_the_fields_member_and_the_calendar_written_in_it()
    {
        var page = Render(() => Ui.Field.Bind(() => _parcel.Day)[Ui.DatePicker[Ui.Calendar.Dropdown().Max(new DateOnly(2027, 6, 1))]]);

        await Say(page, Calendar, "2027-06-02");
        var refused = _parcel.Day;
        await Say(page, Calendar, "2027-05-31");

        Assert.Null(refused);
        Assert.Equal(new DateOnly(2027, 5, 31), _parcel.Day);
        Assert.NotEmpty(page.FindAll("[data-slot=\"calendar\"] select"));
        Assert.Empty(page.FindAll(Typed));
    }

    [Fact]
    public Task A_range_shows_both_its_ends() => In("hu-HU", async () =>
    {
        var page = Render(() => Ui.Field.Bind(() => _parcel.Stay));

        await Say(page, Calendar, "2027-01-20/2027-02-09");

        Assert.Equal(DateRange.Create(new DateOnly(2027, 1, 20), new DateOnly(2027, 2, 9)), _parcel.Stay);
        Assert.Contains("2027. 01. 20. – 2027. 02. 09.", page.Find("button[data-slot=\"popover-trigger\"]").TextContent, StringComparison.Ordinal);
        Assert.Equal(2, page.FindAll("[role=\"grid\"]").Count);
    });

    [Fact]
    public async Task A_time_of_day_is_the_browsers_own_input()
    {
        var page = Render(() => Ui.Field.Bind(() => _parcel.Opens));

        await Say(page, "input[type=\"time\"]", "08:15");

        Assert.Equal(new TimeOnly(8, 15), _parcel.Opens);
    }
}
