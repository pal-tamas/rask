using Rask.Testing;
using Rask.Values;

namespace Rask.UiTests.Components;

using static Rask.Markup;

/// <summary>
///     <c>Ui.DatetimePicker.Bind(() =&gt; m.At)</c> over an app's <see cref="Moment" /> value object: shown on the clocks of
///     <c>Clock.Zone</c>, made again through its generated <c>TryCreate</c> from the moment picked, its own rules said under
///     the picker, and emptied to null.
/// </summary>
public sealed partial class UiDatetimePickerBindTests
{
    private const string Field = "[data-ui-datetime-picker] > input[type=\"hidden\"]";

    private static readonly TimeZoneInfo Budapest = TimeZoneInfo.FindSystemTimeZoneById("Europe/Budapest");
    private static readonly DateTimeOffset Now = new(2026, 11, 20, 9, 0, 0, TimeSpan.Zero);

    private static Rendered Picker(Func<Rask.Core.Component> picker, object model, Action? saved = null) =>
        Acting.Render(() => Form.Model(model).OnSubmit(_ => saved?.Invoke())[picker()]);

    [Fact]
    public async Task A_moment_value_object_is_shown_in_the_app_s_zone_and_made_again_from_the_local_moment_picked()
    {
        using var clock = Clock.Fake(Now, zone: Budapest);
        var slot = new Slot { Opening = OpeningSlot.Create(new DateTime(2026, 7, 8, 6, 0, 0, DateTimeKind.Utc)) };
        var page = Picker(() => Ui.DatetimePicker.Bind(() => slot.Opening).Locale("en-US").Id("at"), slot);
        var shown = page.Find(Field).Attribute("value");

        await page.On(Field).Change("2026-07-09T09:00");
        await Acting.Act(page);

        Assert.Equal("2026-07-08T08:00", shown);
        Assert.Equal(OpeningSlot.FromLocal(new DateTime(2026, 7, 9, 9, 0, 0)), slot.Opening);
        Assert.Equal(new DateTimeOffset(2026, 7, 9, 7, 0, 0, TimeSpan.Zero), slot.Opening!.Utc);
    }

    [Fact]
    public async Task A_moment_its_value_object_refuses_is_said_under_the_picker_and_never_written()
    {
        using var clock = Clock.Fake(Now, zone: Budapest);
        var kept = OpeningSlot.Create(new DateTime(2026, 7, 8, 6, 0, 0, DateTimeKind.Utc));
        var slot = new Slot { Opening = kept };
        var saves = 0;
        var page = Picker(() => Ui.DatetimePicker.Bind(() => slot.Opening).Locale("en-US").Label("Opening").Id("at"), slot, () => saves++);

        await page.On(Field).Change("2026-07-09T09:30");
        await page.On("form").Submit();

        Assert.Equal(OpeningSlot.OnTheHour, page.TextOf("#at-error"));
        Assert.Equal(kept, slot.Opening);
        Assert.Equal(0, saves);
    }

    [Fact]
    public void The_bounds_a_moment_value_object_declares_limit_what_the_picker_offers()
    {
        using var clock = Clock.Fake(Now, zone: Budapest);
        var log = new Log();

        var page = Picker(() => Ui.DatetimePicker.Bind(() => log.At).Locale("en-US").Id("at"), log);

        var calendar = page.Find("[data-rask-calendar]").Attribute("data-rask-calendar");
        Assert.Contains("\"max\":\"2026-11-20\"", calendar, StringComparison.Ordinal);
        Assert.Contains("\"max\":\"2026-11-20T10:00\"", calendar, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_moment_value_object_that_may_hold_none_empties_to_null()
    {
        using var clock = Clock.Fake(Now, zone: Budapest);
        var slot = new Slot { Opening = OpeningSlot.Create(new DateTime(2026, 7, 8, 6, 0, 0, DateTimeKind.Utc)) };
        var page = Picker(() => Ui.DatetimePicker.Bind(() => slot.Opening).Clearable().Locale("en-US").Id("at"), slot);

        await page.On("[aria-label=\"Clear date and time\"]").Click();
        await Acting.Act(page);

        Assert.Null(slot.Opening);
    }

    [Fact]
    public async Task A_moment_value_object_declared_without_a_question_mark_emptied_is_refused_as_required_on_submit()
    {
        using var clock = Clock.Fake(Now, zone: Budapest);
        var shift = new Shift { Starts = OpeningSlot.Create(new DateTime(2026, 7, 8, 6, 0, 0, DateTimeKind.Utc)) };
        var saves = 0;
        var page = Picker(
            () => Ui.DatetimePicker.Bind(() => shift.Starts).Clearable().Locale("en-US").Label("Starts").Id("at"), shift, () => saves++);

        await page.On("[aria-label=\"Clear date and time\"]").Click();
        await page.On("form").Submit();

        Assert.Equal("This field is required.", page.TextOf("#at-error"));
        Assert.Equal(0, saves);
    }

    [Fact]
    public async Task A_picker_whose_mode_is_a_value_binds_a_moment_value_object_too()
    {
        using var clock = Clock.Fake(Now, zone: Budapest);
        var slot = new Slot();
        var page = Picker(() => Ui.DatetimePicker.Mode(Ui.DatetimePickerMode.Single).Bind(() => slot.Opening).Locale("en-US").Id("at"), slot);

        await page.On(Field).Change("2026-07-09T09:00");
        await Acting.Act(page);

        Assert.Equal(OpeningSlot.FromLocal(new DateTime(2026, 7, 9, 9, 0, 0)), slot.Opening);
    }

    private sealed class Slot
    {
        public OpeningSlot? Opening { get; set; }
    }

    private sealed class Shift
    {
        public OpeningSlot Starts { get; set; } = null!;
    }

    private sealed class Log
    {
        public LoggedAt? At { get; set; }
    }
}

/// <summary>A moment on the hour, for <see cref="UiDatetimePickerBindTests" />.</summary>
public sealed partial record OpeningSlot(DateTime Value) : Moment(Value)
{
    /// <summary>What a moment off the hour is refused with.</summary>
    public const string OnTheHour = "An opening starts on the hour.";

    /// <inheritdoc />
    protected override IEnumerable<Problem> Rules()
    {
        if (Utc.Minute != 0)
        {
            yield return Problem.Whole(OnTheHour);
        }
    }
}

/// <summary>A moment no later than now, for <see cref="UiDatetimePickerBindTests" />.</summary>
public sealed partial record LoggedAt(DateTime Value) : Moment(Value, NotAfterNow: true);
