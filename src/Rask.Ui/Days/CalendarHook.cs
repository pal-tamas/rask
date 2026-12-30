using System.Buffers;
using System.Text.Json;

namespace Rask;

/// <summary>What a calendar tells the runtime that draws it from the first paint on (rask-calendar.ts): how days are chosen, the limits, the culture's names, shadcn's classes.</summary>
internal static class CalendarHook
{
    internal static string Config(CalendarAsk ask)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var json = new Utf8JsonWriter(buffer))
        {
            json.WriteStartObject();
            json.WriteString("mode", ask.Mode);
            json.WriteString("today", ChosenDays.Text(ask.Today));
            if (ask.Min is { } min)
            {
                json.WriteString("min", ChosenDays.Text(min));
            }

            if (ask.Max is { } max)
            {
                json.WriteString("max", ChosenDays.Text(max));
            }

            if (ask.Month is { } month)
            {
                json.WriteString("openTo", ChosenDays.Text(month));
                json.WriteBoolean("forceOpenTo", true); // what the page says, whatever is chosen
            }

            Names(json, "unavailable", [.. ask.Off.Select(ChosenDays.Text)]);
            json.WriteNumber("startDay", (int)ask.Culture.DateTimeFormat.FirstDayOfWeek);
            json.WriteNumber("months", ask.Months);
            json.WriteBoolean("fixedWeeks", ask.FixedWeeks);
            json.WriteBoolean("weekNumbers", ask.WeekNumbers);
            json.WriteBoolean("required", ask.Required);
            json.WriteString("previous", RaskStrings.Get(RaskString.PickerPreviousMonth, "Previous month"));
            json.WriteString("next", RaskStrings.Get(RaskString.PickerNextMonth, "Next month"));
            Culture(json, ask.Culture.DateTimeFormat);
            json.WriteStartObject("look");
            json.WriteEndObject();
            Plain(json, ask);
            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    private static void Culture(Utf8JsonWriter json, DateTimeFormatInfo names)
    {
        json.WriteStartObject("culture");
        Names(json, "months", names.MonthNames);
        Names(json, "monthsGenitive", names.MonthGenitiveNames);
        Names(json, "monthsAbbreviated", names.AbbreviatedMonthNames);
        Names(json, "monthsAbbreviatedGenitive", names.AbbreviatedMonthGenitiveNames);
        Names(json, "days", names.DayNames);
        Names(json, "daysAbbreviated", names.AbbreviatedDayNames);
        json.WriteString("long", names.LongDatePattern);
        json.WriteString("yearMonth", names.YearMonthPattern);
        json.WriteString("medium", names.LongDatePattern);
        json.WriteEndObject();
    }

    // shadcn's classes by react-day-picker's names for its parts.
    private static void Plain(Utf8JsonWriter json, CalendarAsk ask)
    {
        json.WriteStartObject("plain");
        foreach (var (name, look) in new[]
                 {
                     ("month", UiLook.CalendarMonth), ("caption", UiLook.CalendarMonthCaption), ("label", UiLook.CalendarCaptionLabel), ("dropdowns", UiLook.CalendarDropdowns),
                     ("dropdownRoot", UiLook.CalendarDropdownRoot), ("dropdown", UiLook.CalendarDropdown), ("dropdownLabel", CalendarDrawing.ListLabel), ("arrow", CalendarDrawing.Arrow),
                     ("grid", UiLook.CalendarMonthGrid), ("week", UiLook.CalendarWeek), ("weekNumber", UiLook.CalendarWeekNumber), ("weekNumberBox", UiLook.CalendarDiv), ("day", UiLook.CalendarDay),
                     ("start", UiLook.CalendarRangeStart), ("middle", UiLook.CalendarRangeMiddle), ("end", UiLook.CalendarRangeEnd), ("today", UiLook.CalendarToday),
                     ("outside", UiLook.CalendarOutside), ("disabled", UiLook.CalendarDisabled), ("hidden", UiLook.CalendarHidden), ("button", CalendarDrawing.DayButton),
                     ("monthName", RaskStrings.Get(RaskString.DatePickerMonth, "Month")), ("yearName", RaskStrings.Get(RaskString.DatePickerYear, "Year")),
                 })
        {
            json.WriteString(name, look);
        }

        json.WriteBoolean("outsideDays", ask.OutsideDays);
        if (ask.Lists)
        {
            json.WriteStartArray("years");
            json.WriteNumberValue(ask.Years.First);
            json.WriteNumberValue(ask.Years.Last);
            json.WriteEndArray();
        }

        json.WriteEndObject();
    }

    private static void Names(Utf8JsonWriter json, string name, string[] names)
    {
        json.WriteStartArray(name);
        foreach (var one in names)
        {
            json.WriteStringValue(one);
        }

        json.WriteEndArray();
    }
}
