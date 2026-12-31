namespace Rask;

/// <summary>
///     A day, as the reader writes one (<c>2027. 01. 05.</c>, <c>20270105</c>, <c>01.05</c>) or picks it from a calendar: what <c>Ui.Field.Bind(() =&gt; r.Day)</c>
///     draws over a <c>DateOnly</c>. What cannot be read is said under the field.
/// </summary>
/// <typeparam name="T">A <c>DateOnly</c> or a <c>DateOnly?</c>.</typeparam>
internal sealed partial class BoundDay<T> : UiBound<T>
{
    private bool _open;

    /// <inheritdoc />
    protected override Component? Render() =>
        Ui.InputGroup[
            Ui.InputGroupInput.Bind(Bind!).Type(InputType.Text).Id(ControlId).Autocomplete("off").Data("rask-day-typed", ""),
            Ui.InputGroupAddon.InlineEnd[
                Ui.Popover.Open(_open).OnOpenChange(open => _open = open)[
                    Ui.PopoverTrigger[Ui.InputGroupButton.IconXs.Aria("label", RaskStrings.Get(RaskString.DateOpen, "Calendar"))[Lucide.Calendar]],
                    Ui.PopoverContent.Class("w-auto overflow-hidden p-0").Align(Ui.Align.End).AlignOffset(-8).SideOffset(10)[
                        Ui.Calendar.Bind(Bind!).Id(ControlId + "-days").AfterBind(Picked)]]]];

    private Task Picked(T day)
    {
        _open = false;
        return Task.CompletedTask;
    }
}
