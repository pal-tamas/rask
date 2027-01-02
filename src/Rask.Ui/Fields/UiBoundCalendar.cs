namespace Rask;

/// <summary>shadcn's <c>Calendar</c>: a month to pick a day from, several days, or a range, by what the member holds.</summary>
/// <remarks>
///     <para>
///         <c>Ui.Calendar.Bind(() =&gt; r.Day)</c> over a <c>DateOnly</c> picks one, over a collection of them several, over a <c>DateRange</c> its two ends. The months,
///         the names and the first day of the week are the reader's culture's.
///     </para>
///     <para>
///         The browser turns the months and walks the days: the arrows by a day and a week, Home and End to the ends of the week, PageUp and PageDown by a month, with Shift by a
///         year. The page hears what was chosen.
///     </para>
/// </remarks>
/// <typeparam name="T">The member's type.</typeparam>
[RaskChainEntry("UiCalendar")]
public sealed partial class UiBoundCalendar<T> : UiBound<T>, ILockedControl
{
    private EditContext? _form;
    private T? _own;
    private bool _kept;
    private DateOnly? _turned;

    // The month shown while a day was chosen: a calendar the reader clears, or the page does, stays where he is and does not go to today's month.
    private DateOnly? _seen;
    private int _turn;
    private Func<DateOnly, Component?>? _draws;

    /// <summary>The first day that can be picked.</summary>
    public DateOnly? Min { get; set; }

    /// <summary>The last day that can be picked.</summary>
    public DateOnly? Max { get; set; }

    /// <summary>Days that can't be picked.</summary>
    public IReadOnlyCollection<DateOnly>? Unavailable { get; set; }

    /// <summary>A day of the month it opens on; that of the day chosen, or today's, when unset.</summary>
    public DateOnly? Month { get; set; }

    /// <summary>How many months are drawn beside each other.</summary>
    public int? NumberOfMonths { get; set; }

    /// <summary>Whether the month and the year are chosen from lists: for a day far away, such as a date of birth.</summary>
    public bool? Dropdown { get; set; }

    /// <summary>Whether the days of the months around are drawn. They are.</summary>
    public bool? ShowOutsideDays { get; set; }

    /// <summary>Whether each week is numbered.</summary>
    public bool? ShowWeekNumber { get; set; }

    /// <summary>Whether every month is six weeks tall, so nothing under it moves.</summary>
    public bool? FixedWeeks { get; set; }

    bool ILockedControl.Locked => IsLocked;

    string INamesDrawnControls.Called => "Ui.Calendar";

    string? INamesDrawnControls.PostsUnder => PostsUnder;

    // One day posts as its member's date; several and a range have no field a plain form could read.
    private string? PostsUnder => Mode is "single" ? DrawnDisabled.PostsUnder(null, Bind) : null;

    private static string Mode { get; } = ChosenDays.ModeOf(typeof(T));

    private object? Held()
    {
        var (_, context, current) = FormCommit.Resolve(this);
        _form = context ?? _form;
        return _kept ? _own : current;
    }

    private CalendarAsk Asking() => Asking(ChosenDays.Of(Held()));

    private CalendarAsk Asking(DateOnly[] chosen) => new()
    {
        Mode = Mode,
        Chosen = chosen,
        Today = Clock.Today,
        Culture = CultureInfo.CurrentCulture,
        Min = IsLocked ? DateOnly.MaxValue : Min,
        Max = Max,
        Month = Month ?? (chosen.Length == 0 ? _turned ?? _seen : null),
        Off = Unavailable ?? [],
        Months = Math.Max(1, NumberOfMonths ?? 1),
        FixedWeeks = FixedWeeks == true,
        WeekNumbers = ShowWeekNumber == true,
        OutsideDays = ShowOutsideDays != false,
        Lists = Dropdown == true,
        DayButton = _draws,
        Required = !Answers.MayBeNone(typeof(T), Bind),
    };

    /// <inheritdoc cref="UiCalendar.DayButton" />
    public UiBoundCalendar<T> DayButton(Func<DateOnly, Component?>? draws)
    {
        _draws = draws;
        BuilderRuntime.MarkChanged(this);
        return this;
    }

    // What the browser announced: only what it could have drawn, of days the reader can press.
    private Task Announced(string text)
    {
        if (IsLocked || ChosenDays.Read(text, Mode) is not { } days || days.Any(Asking().Refuses))
        {
            return Task.CompletedTask;
        }

        var value = ChosenDays.As(typeof(T), days, Held()) is { } made ? (T)made : default!;
        if (Bind is null && !OnChange.HasValue)
        {
            (_own, _kept) = (value, true);
            return Task.CompletedTask;
        }

        var (accessor, context, _) = FormCommit.Resolve(this);
        return FormCommit.CommitAsync(this, accessor, context ?? _form, value);
    }

    // The browser turned to a month whose days it has no drawing of.
    private void Turned(string text) => _turned = DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var month) ? new DateOnly(month.Year, month.Month, 1) : _turned;

    /// <inheritdoc />
    protected override Component? Render()
    {
        var ask = Asking();
        if (Month is null && ask.Chosen.Length > 0)
        {
            _seen = ask.View;
        }

        var months = ask.Months;
        return UiCalendar.Drawn(Said(Div.Id(Bind is null ? Id : ControlId).Class(UiLook.CalendarRoot).Aria(Names().Where(static n => n.Key is "labelledby" or "describedby").ToDictionary(StringComparer.Ordinal))
            .Data(("slot", "calendar"), ("rask-calendar", CalendarHook.Config(ask)))), Class)[
            Input.Key("held").Value(ChosenDays.Write(ask.Chosen, Mode)).Type(InputType.Hidden).Name(IsLocked ? null : PostsUnder).OnChange(Announced),
            _draws is { } draws
                ? Fragment.Key("days")[
                    Input.Value(string.Empty).Type(InputType.Hidden).Data(("rask-calendar-part", "turned"), ("rask-unguarded", "")).OnChange(Turned),
                    CalendarDrawing.Days(draws, [.. Enumerable.Range(0, months).Select((_turned ?? ask.View).AddMonths)], ++_turn)]
                : null,
            Div.Key("months").Class(UiLook.CalendarMonths)[
                Div.Key("nav").Class(UiLook.CalendarNav)[
                    Step("previous", RaskStrings.Get(RaskString.PickerPreviousMonth, "Previous month"), UiLook.CalendarButtonPrevious, ask.Min is { } min && ask.View.AddDays(-1) < min)[Lucide.ChevronLeft],
                    Step("next", RaskStrings.Get(RaskString.PickerNextMonth, "Next month"), UiLook.CalendarButtonNext, ask.Max is { } max && ask.View.AddMonths(months) > max)[Lucide.ChevronRight]
                ],
                OpaqueBox.Key("grids").Class("ui-no-box").Data(("rask-calendar-part", "months"), ("rask-contain-keys", "Arrows Home End PageUp PageDown"))[CalendarDrawing.Months(ask)]
            ]
        ];
    }

    private static HTMLButtonElement Step(string part, string name, string look, bool off) =>
        Markup.Button.Key(part).Type(ButtonType.Button).Class(UiLook.Button, UiLook.ButtonVariantGhost, look).Disabled(off).Aria("label", name).Data(("slot", "button"), ("rask-calendar-part", part));
}
