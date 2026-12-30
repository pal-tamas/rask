using System.Buffers;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Rask.TestSupport;

namespace Rask.OldTests.Components;

/// <summary>
///     One case table, two writers: what <c>rask-hooks/calendar.ts</c> and <c>rask-hooks/lib/datetime.ts</c> draw in the browser after the
///     first paint — a month's rows and week numbers, a day in each of the culture's patterns, a time in each of the
///     picker's — is held, case by case, to what .NET wrote on that paint.
/// </summary>
/// <remarks>
///     <para>
///     The C# owns the table. It builds the culture data exactly as the components hand it to the browser
///     (<see cref="UiCalendarHook.Config" />'s <c>culture</c>, <see cref="UiDatetimePickerText.WriteTimeWords" />),
///     computes the components' own answer (<see cref="UiCalendarGrid.Weeks" />, <c>ToString("D")</c>,
///     <see cref="UiDatePickerText.Medium" />, <see cref="UiDatetimePickerText.Time" />…), and runs the same cases
///     through the TypeScript on Jint (<c>CalendarMatrixFixture.ts</c>). A copy that drifts fails here, naming the case.
///     </para>
///     <para>
///     Gregorian cultures only: the script counts years and months as the Gregorian calendar does, and a culture whose
///     default calendar is another (<c>th-TH</c>'s Buddhist years, <c>ar-SA</c>'s Hijri months) is a known gap.
///     </para>
/// </remarks>
public sealed class CalendarScriptMatrixTests
{
    private const string Fixture = "CalendarMatrixFixture";

    // Genitive months (ru uk pl cs el lt ca), quoted literals (ru pt-BR es ca lt), a period before the time (ko),
    // periods of their own (hu ja ko zh), a time separator that is no colon (da fi), and each first day of the week.
    public static TheoryData<string> Cultures =>
    [
        "en-US", "en-GB", "de-DE", "fr-FR", "es-ES", "pt-BR", "ca-ES", "it-IT", "nl-NL", "ru-RU", "uk-UA", "pl-PL",
        "cs-CZ", "hu-HU", "el-GR", "lt-LT", "fi-FI", "da-DK", "sv-SE", "tr-TR", "ja-JP", "ko-KR", "zh-CN", "vi-VN",
    ];

    // Leap days, month ends, single-digit days and months, two-digit years, centuries that are and are not leap.
    private static readonly DateOnly[] Days =
    [
        new(2026, 1, 1), new(2026, 2, 28), new(2024, 2, 29), new(2000, 2, 29), new(2026, 3, 5), new(2026, 5, 15),
        new(2026, 6, 1), new(2026, 7, 4), new(2026, 9, 30), new(2026, 10, 27), new(2026, 12, 31), new(2005, 1, 9),
        new(1900, 3, 1), new(2100, 11, 11),
    ];

    // Midnight and noon on both sides, single-digit hours and minutes, the last minute of the day.
    private static readonly int[] Minutes = [0, 1, 5, 59, 60, (9 * 60) + 5, (11 * 60) + 59, 12 * 60, (12 * 60) + 1, (13 * 60) + 30, (21 * 60) + 45, (23 * 60) + 59];

    // Februaries of 28 days that fill four rows (2015 from Sunday, 2021 from Monday), of 29, and century years;
    // every month of one year; the turns of the year with an ISO week 53 (2020) and a week 52.
    private static readonly DateOnly[] Months =
    [
        new(2015, 2, 1), new(2021, 2, 1), new(2023, 2, 1), new(2024, 2, 1), new(2000, 2, 1), new(1900, 2, 1), new(2100, 2, 1),
        .. Enumerable.Range(1, 12).Select(month => new DateOnly(2026, month, 1)),
        new(2020, 12, 1), new(2021, 1, 1), new(2027, 1, 1),
    ];

    private static readonly DateOnly Today = new(2026, 10, 27);

    [Theory]
    [MemberData(nameof(Cultures))]
    public void The_browser_writes_every_day_in_every_pattern_as_the_first_paint_does(string name)
    {
        var culture = CultureInfo.GetCultureInfo(name);
        var names = CalendarCulture(culture);
        var cases = DayCases(culture, names);

        var answers = ScriptFixture.Run(Fixture, "days", ScriptMatrix.Inputs(cases), names.GetRawText());

        var drift = ScriptMatrix.Drift(cases, answers);
        Assert.True(drift.Count == 0, ScriptMatrix.Report(cases, drift));
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public void The_browser_writes_every_time_in_every_pattern_as_the_first_paint_does(string name)
    {
        var culture = CultureInfo.GetCultureInfo(name);
        var cases = TimeCases(culture);

        var answers = ScriptFixture.Run(Fixture, "times", ScriptMatrix.Inputs(cases), TimeWords(culture));

        var drift = ScriptMatrix.Drift(cases, answers);
        Assert.True(drift.Count == 0, ScriptMatrix.Report(cases, drift));
    }

    [Fact]
    public void The_browser_draws_every_month_from_every_first_day_of_the_week_in_the_rows_the_first_paint_does()
    {
        var cases = WeekCases();

        var answers = ScriptFixture.Run(Fixture, "weeks", ScriptMatrix.Inputs(cases));

        var drift = ScriptMatrix.Drift(cases, answers);
        Assert.Equal(Months.Length * 7 * 2, cases.Count);
        Assert.True(drift.Count == 0, ScriptMatrix.Report(cases, drift));
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public void Every_culture_of_the_table_counts_its_days_as_the_gregorian_calendar_does(string name)
    {
        var culture = CultureInfo.GetCultureInfo(name);

        var calendar = culture.DateTimeFormat.Calendar;

        Assert.IsType<GregorianCalendar>(calendar);
    }

    // The culture's names and patterns, as data-rask-calendar carries them to the browser.
    private static JsonElement CalendarCulture(CultureInfo culture)
    {
        var options = new UiCalendarOptions(Today, culture, culture.DateTimeFormat.FirstDayOfWeek, Ui.CalendarSize.Base, 1) { Navigation = false };
        using var config = JsonDocument.Parse(UiCalendarHook.Config(options, "single"));
        return config.RootElement.GetProperty("culture").Clone();
    }

    // A datetime picker's periods and time separator, as its `time` configuration carries them to the browser.
    private static string TimeWords(CultureInfo culture)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var json = new Utf8JsonWriter(buffer))
        {
            json.WriteStartObject();
            UiDatetimePickerText.WriteTimeWords(json, culture);
            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    // Each pattern the browser writes a day in, beside the call that writes it on the first paint: the grid's
    // day names and heading (UiCalendarGrid), the picker's button (UiDatePickerText), a range end in this year
    // (UiDatetimePickerText.Range).
    private static List<ScriptMatrix.Case> DayCases(CultureInfo culture, JsonElement names)
    {
        var patterns = new (string Name, string Pattern, Func<DateOnly, string> Written)[]
        {
            ("long", names.GetProperty("long").GetString()!, day => day.ToString("D", culture)),
            ("yearMonth", names.GetProperty("yearMonth").GetString()!, day => day.ToString("Y", culture)),
            ("medium", names.GetProperty("medium").GetString()!, day => UiDatePickerText.Medium(day, culture)),
            ("monthDay", UiDatetimePickerText.MonthDayPattern(culture), day => day.ToString(UiDatetimePickerText.MonthDayPattern(culture), culture)),
        };

        return [.. patterns.SelectMany(pattern => Days.Select(day => new ScriptMatrix.Case(
            $"{culture.Name} {pattern.Name} \"{pattern.Pattern}\" {Iso(day)}",
            new { iso = Iso(day), pattern = pattern.Pattern },
            [pattern.Written(day)])))];
    }

    // The picker's three patterns — 12-hour, 24-hour and the culture's own — and, for one that tells AM from PM,
    // what a one-day range's start drops its period to.
    private static List<ScriptMatrix.Case> TimeCases(CultureInfo culture)
    {
        var patterns = new[] { Ui.DatetimePickerTimeFormat.TwelveHour, Ui.DatetimePickerTimeFormat.TwentyFourHour, Ui.DatetimePickerTimeFormat.Auto }
            .Select(format => UiDatetimePickerText.TimePattern(format, culture))
            .Distinct(StringComparer.Ordinal)
            .SelectMany(pattern => UiDatetimePickerText.TwelveHour(pattern)
                ? new[] { (Pattern: pattern, Bare: false), (Pattern: pattern, Bare: true) }
                : [(Pattern: pattern, Bare: false)]);

        return [.. patterns.SelectMany(at => Minutes.Select(minutes => TimeOnly.FromTimeSpan(TimeSpan.FromMinutes(minutes))).Select(time => new ScriptMatrix.Case(
            $"{culture.Name} \"{at.Pattern}\"{(at.Bare ? " without its period" : "")} {time.ToString("HH:mm", CultureInfo.InvariantCulture)}",
            new { minutes = (time.Hour * 60) + time.Minute, pattern = at.Pattern, unperiod = at.Bare },
            [UiDatetimePickerText.Time(time, at.Bare ? UiDatetimePickerText.Unperiod(at.Pattern) : at.Pattern, culture)])))];
    }

    // A row is written as its ISO week, then its seven days.
    private static List<ScriptMatrix.Case> WeekCases() =>
    [
        .. from month in Months
           from startDay in Enum.GetValues<DayOfWeek>()
           from fixedWeeks in new[] { false, true }
           let options = new UiCalendarOptions(Today, CultureInfo.InvariantCulture, startDay, Ui.CalendarSize.Base, 1) { FixedWeeks = fixedWeeks }
           select new ScriptMatrix.Case(
               $"{Iso(month)[..7]} from {startDay}{(fixedWeeks ? ", six rows" : "")}",
               new { month = Iso(month), startDay = (int)startDay, fixedWeeks },
               [.. UiCalendarGrid.Weeks(options, month).Select(Row)]),
    ];

    private static string Row(DateOnly[] week) =>
        UiCalendarGrid.WeekOf(week).ToString(CultureInfo.InvariantCulture) + ":" + string.Join(' ', week.Select(Iso));

    private static string Iso(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
