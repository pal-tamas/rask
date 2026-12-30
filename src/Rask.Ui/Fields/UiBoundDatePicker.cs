using System.Runtime.CompilerServices;
using Rask.Values;

namespace Rask;

/// <summary>shadcn's date picker over a member: the button of a day, of a range of days, or, for a moment, with a time beside it.</summary>
/// <remarks>
///     A <c>Ui.Calendar</c> written inside is the one that opens, so what a calendar can say is said there: a date of birth is
///     <c>Ui.DatePicker.Bind(() =&gt; r.Born)[Ui.Calendar.Dropdown()]</c>. A day that is typed is <c>Ui.Input.Bind(() =&gt; r.Day)</c>.
/// </remarks>
/// <typeparam name="T">The member's type: a day, a moment, a <c>DateRange</c>, or any of them with nothing chosen.</typeparam>
[RaskChainEntry("UiDatePicker")]
public sealed partial class UiBoundDatePicker<T> : UiBound<T>
{
    // The time typed before there is a day to put it on.
    private readonly StrongBox<TimeOnly?> _waiting = new();
    private EditContext? _form;
    private T? _own;
    private bool _kept;

    /// <inheritdoc cref="UiDatePicker.Placeholder" />
    public string? Placeholder { get; set; }

    private static bool Ranges => typeof(DateRange).IsAssignableFrom(typeof(T));

    /// <inheritdoc />
    protected override Component? Render()
    {
        var (_, context, current) = FormCommit.Resolve(this);
        _form = context ?? _form;
        object? held = _kept ? _own : current;
        var written = (Children ?? []).OfType<UiCalendar>().FirstOrDefault();
        if (Ranges)
        {
            return Range(held as DateRange, written);
        }

        var (day, time) = ReaderDays.Parts(held);
        var words = day?.ToString(DayWriting.Long(CultureInfo.CurrentCulture), CultureInfo.CurrentCulture) ?? Waits();
        var picker = DayPopup.Ask(new DayPopupAsk
        {
            Opener = Button(day is null)[words, Lucide.ChevronDown], Name = words, Day = day, Written = written, Keeps = !Answers.MayBeNone(typeof(T), Bind), Last = DayWriting.Last(Bind),
            Pick = picked => Write(DayWriting.Spelled(typeof(T), picked, time ?? _waiting.Value)),
        });
        return Moments
            ? Div.Class("ui-date-time")[picker, DayTime.Ask(DayTimeAsk.Of(this, _form, held, _waiting, IsLocked, Write))]
            : picker;
    }

    private static bool Moments => ReaderDays.AreMoments(typeof(T));

    private string Waits() => Placeholder ?? (Ranges
        ? RaskStrings.Get(RaskString.DatePickerRangePlaceholder, "Pick a date range")
        : RaskStrings.Get(RaskString.DatePickerPlaceholder, "Pick a date"));

    private UiButton Button(bool empty) =>
        Ui.Button.Outline.Id(ControlId).Class("ui-date-picker", Class).Disabled(IsLocked)
            .Aria(Names().Where(static n => !string.Equals(n.Key, "required", StringComparison.Ordinal)).ToDictionary(StringComparer.Ordinal)).Data("empty", empty ? "true" : "false");

    // shadcn's range recipe: the calendar's icon first, two months, and it stays open.
    private DayPopup Range(DateRange? held, UiCalendar? written)
    {
        var words = held is null ? Waits() : Format.Value(held);
        return DayPopup.Ask(new DayPopupAsk
        {
            Opener = Button(held is null).Data("range", "true")[Lucide.Calendar, words], Name = words,
            Whole = () => (written ?? Ui.Calendar).Showing(Months().Id(ControlId + "-days").NumberOfMonths(2), DayWriting.Last(Bind)),
        });
    }

    private UiBoundCalendar<T> Months()
    {
        if (Bind is { } bind)
        {
            return Ui.Calendar.Bind(bind).Validate(Validate).AfterBind(AfterBind);
        }

        return Ui.Calendar.Value(_kept ? _own : Value).OnChange(Chosen);
    }

    private Task Chosen(T? value)
    {
        (_own, _kept) = (value, !OnChange.HasValue);
        return OnChange.HasValue ? OnChange.Invoke(value!).AsTask() : Task.CompletedTask;
    }

    private Task Write(string spelled)
    {
        if (IsLocked)
        {
            return Task.CompletedTask;
        }

        if (Bind is null && !OnChange.HasValue)
        {
            _own = spelled.Length > 0 && BoundFieldHandlers.TryParseTyped(typeof(T), spelled, out var read) ? (T?)read : default;
            _kept = true;
            return Task.CompletedTask;
        }

        return DayWriting.Write(this, _form, spelled);
    }
}
