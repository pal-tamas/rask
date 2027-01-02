using Rask.Core;

namespace Rask.OldTests.Flux;

/// <summary>
///     The two clocks Flux's docs pages run on, for a parity page to run on the same ones.
/// </summary>
/// <remarks>
///     The examples were measured in a browser held at 15 January 2026, which is the day a calendar there takes for today,
///     while the dates they are given are those of the real day.
/// </remarks>
internal static class FluxClock
{
    /// <summary>What the measuring browser says today is.</summary>
    internal static readonly DateOnly Today = new(2026, 1, 15);

    /// <summary>Flux's <c>now()</c>: the day the docs page was rendered.</summary>
    internal static DateOnly Now => DateOnly.FromDateTime(DateTime.UtcNow);

    /// <summary>Flux's <c>now()-&gt;day(n)</c>.</summary>
    internal static DateOnly Day(int day) => new(Now.Year, Now.Month, day);

    /// <summary>
    ///     What the measuring browser says the time is: noon UTC on <see cref="Today" />, in this machine's zone, which
    ///     is the zone that browser runs in.
    /// </summary>
    internal static DateTime Moment { get; } =
        TimeZoneInfo.ConvertTimeFromUtc(new DateTime(2026, 1, 15, 12, 0, 0, DateTimeKind.Utc), TimeZoneInfo.Local);

    /// <summary>The time of day of <see cref="Moment" />.</summary>
    internal static TimeOnly Time => TimeOnly.FromDateTime(Moment);

    /// <summary>Tells a datetime picker it is <paramref name="time" /> now, as the measuring browser tells Flux's.</summary>
    internal static T At<T>(this T picker, TimeOnly time)
        where T : UiDatetimePickerControl<DateTime>
    {
        picker.Now = time;
        return picker;
    }

    /// <inheritdoc cref="At{T}(T, TimeOnly)" />
    internal static UiDatetimePickerRange At(this UiDatetimePickerRange picker, TimeOnly time)
    {
        picker.Now = time;
        return picker;
    }

    /// <summary>Tells a control it is <paramref name="today" />, as the measuring browser tells Flux's.</summary>
    internal static T On<T>(this T control, DateOnly today)
        where T : Component, IUiClock
    {
        control.Today = today;
        return control;
    }
}
