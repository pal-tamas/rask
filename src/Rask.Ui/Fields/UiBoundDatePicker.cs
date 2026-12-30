namespace Rask;

/// <summary>shadcn's date picker over a member: a day, or, for a moment, the calendar button with a time beside it.</summary>
/// <typeparam name="T"><c>DateOnly</c> or <c>DateTime</c>, or either with nothing chosen.</typeparam>
[RaskChainEntry("UiDatePicker")]
public sealed partial class UiBoundDatePicker<T> : UiBound<T>
{
    private bool _open;

    /// <inheritdoc cref="UiDatePicker.Placeholder" />
    public string? Placeholder { get; set; }

    private static bool HasTime => (Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T)) == typeof(DateTime);

    private static (DateOnly? Day, TimeOnly Time) Parts(object? held) => held switch
    {
        DateOnly day when day != default => (day, default),
        DateTime moment when moment != default => (DateOnly.FromDateTime(moment), TimeOnly.FromDateTime(moment)),
        _ => (null, default),
    };

    private Task Set(DateOnly? day, TimeOnly time) =>
        Commit(day is { } chosen ? Held(chosen, time) : default!);

    // As the member holds it: a day, or the moment of it.
    private static T Held(DateOnly day, TimeOnly time) => (T)(HasTime ? (object)day.ToDateTime(time) : day);

    private async Task Pick(DateOnly? day)
    {
        _open = false;
        if (day is null && !Answers.MayBeNone(typeof(T), Bind))
        {
            return; // the chosen day pressed again, where no day is no answer
        }

        await Set(day, Parts(Current()).Time);
    }

    /// <inheritdoc />
    protected override Component? Render()
    {
        var (day, time) = Parts(Current());
        var words = day?.ToString("D", CultureInfo.CurrentCulture) ?? Placeholder ?? RaskStrings.Get(RaskString.DatePickerPlaceholder, "Pick a date");
        var trigger = Ui.Button.Outline.Id(ControlId).Class("ui-date-picker", Class).Disabled(IsLocked).Aria(Names().Where(static n => !string.Equals(n.Key, "required", StringComparison.Ordinal)).ToDictionary(StringComparer.Ordinal)).Data("empty", day is null ? "true" : "false")[words, Lucide.ChevronDown];
        Component picker = Ui.Popover[
            Ui.PopoverTrigger[trigger],
            Ui.PopoverContent.Align(Ui.Align.Start).Class("ui-date-picker-content").AriaLabel(words).Held(_open, shown => { _open = shown; return Task.CompletedTask; })[
                Ui.Calendar.Value(day).OnChange(Pick)
            ]
        ];
        return HasTime
            ? Div.Class("ui-date-time")[picker, Input.Value(time.ToString("HH:mm", CultureInfo.InvariantCulture)).Type(InputType.Time).Class(UiLook.Input).Data("slot", "input").Disabled(IsLocked || day is null)
                .Aria("label", RaskStrings.Get(RaskString.DatetimePickerTime, "Time")).OnChange(text => Set(day, TimeOnly.TryParse(text, CultureInfo.InvariantCulture, out var chosen) ? chosen : time))]
            : picker;
    }
}
