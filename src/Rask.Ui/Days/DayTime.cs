namespace Rask;

/// <summary>shadcn's time picker beside a day: the browser's own time input. It holds what is typed before the day until there is one.</summary>
internal sealed partial class DayTime : Component
{
    /// <summary>What the field around it asks.</summary>
    public required DayTimeAsk Ask { get; set; }

    private Task Typed(string text)
    {
        var time = TimeOnly.TryParse(text, CultureInfo.InvariantCulture, out var typed) ? typed : (TimeOnly?)null;
        if (Ask.Day is { } day)
        {
            return Ask.Write(ReaderDays.Spell(day, time ?? TimeOnly.MinValue));
        }

        Ask.Waiting.Value = time;
        return time is null ? Ask.Write("") : Ask.Unread();
    }

    /// <inheritdoc />
    protected override Component? Render() =>
        Input.Value((Ask.Time ?? Ask.Waiting.Value)?.ToString("HH:mm", CultureInfo.InvariantCulture)).Type(InputType.Time).Class(UiLook.Input).Data("slot", "input").Disabled(Ask.Locked)
            .Aria("label", RaskStrings.Get(RaskString.DatetimePickerTime, "Time")).OnChange(Typed);
}
