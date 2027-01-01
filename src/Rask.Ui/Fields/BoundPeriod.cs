namespace Rask;

/// <summary>A period, from a day to a day, with the usual ones a press away: what <c>Ui.Field.Bind(() =&gt; r.Issued)</c> draws over a <c>DateRange</c>.</summary>
/// <typeparam name="T">A <c>DateRange</c> or a <c>DateRange?</c>.</typeparam>
internal sealed partial class BoundPeriod<T> : UiBound<T>
{
    private static (RaskString Words, string English, Func<DateOnly, Rask.Values.DateRange> Days)[] Presets =>
    [
        (RaskString.DateToday, "Today", today => Rask.Values.DateRange.Of(today)),
        (RaskString.DateYesterday, "Yesterday", today => Rask.Values.DateRange.Of(today.AddDays(-1))),
        (RaskString.DateThisWeek, "This week", today => { var monday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7)); return Rask.Values.DateRange.Create(monday, monday.AddDays(6)); }),
        (RaskString.DateThisMonth, "This month", today => Rask.Values.DateRange.Month(today.Year, today.Month)),
        (RaskString.DateLastMonth, "Last month", today => Rask.Values.DateRange.Month(today.AddMonths(-1).Year, today.AddMonths(-1).Month)),
    ];

    /// <inheritdoc />
    protected override bool BypassRenderCache => true;

    /// <inheritdoc />
    protected override Component? Render() =>
        Ui.Popover[
            Ui.PopoverTrigger[
                Ui.Button.Outline.Id(ControlId).Class("ui-period-trigger")[Lucide.Calendar, ExpressionAccessor.Parse(Bind!).Getter()?.ToString() ?? RaskStrings.Get(RaskString.DateRangePlaceholder, "Choose a period…")]],
            Ui.PopoverContent.Class("ui-period-popover").Align(Ui.Align.Start)[
                Ui.Calendar.Value(Current()).Id(ControlId + "-days").OnChange(Picked).NumberOfMonths(2).Dropdown(),
                Markup.Div.Class("ui-period-presets")[
                    Presets.Select(preset => Ui.Button.Key(preset.English).Outline.Sm.OnClick(() => Pick(preset.Days(Clock.Today)))[RaskStrings.Get(preset.Words, preset.English)]),
                    Ui.Button.Key("clear").Ghost.Sm.OnClick(() => Pick(null))[RaskStrings.Get(RaskString.DateClear, "Clear")]]]];

    private Task Picked(T days) => Pick((Rask.Values.DateRange?)(object?)days);

    private async Task Pick(Rask.Values.DateRange? days)
    {
        var member = ExpressionAccessor.Parse(Bind!);
        member.Setter(days);
        await Binding.NotifyAndValidateField(Binding.ResolveBindingContext(member.Target), member.Field);
        await AfterBind.Invoke((T)(object?)days!);
    }
}
