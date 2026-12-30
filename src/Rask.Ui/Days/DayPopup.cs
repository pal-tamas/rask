namespace Rask;

/// <summary>The calendar of a day field in its popover: picking a day closes it.</summary>
internal sealed partial class DayPopup : Component
{
    private bool _open;

    /// <summary>What the field around it asks.</summary>
    public required DayPopupAsk Ask { get; set; }

    private Task Pick(DateOnly? day)
    {
        _open = false;
        return day is null && Ask.Keeps ? Task.CompletedTask : Ask.Pick!(day);
    }

    /// <inheritdoc />
    protected override Component? Render() => Ui.Popover.Open(_open).OnOpenChange(open => _open = open)[
        Ui.PopoverTrigger[Ask.Opener],
        Ui.PopoverContent.Align(Ask.Align).SideOffset(Ask.Gap).AlignOffset(Ask.Shift).Class("ui-date-picker-content").Aria("label", Ask.Name)[
            Ask.Whole?.Invoke() ?? (Ask.Written ?? Ui.Calendar).Showing(Ui.Calendar.Value(Ask.Day).OnChange(Pick).Keeping(Ask.Keeps), Ask.Last)
        ]
    ];
}
