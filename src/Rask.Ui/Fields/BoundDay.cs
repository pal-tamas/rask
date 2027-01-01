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
    protected override Component? Render()
    {
        // The typed text is read by the input inside, which registers the field; this says what it could not read, if that was taken away.
        _ = Current();
        SayUnreadAgain();
        return Draw();
    }

    private Component Draw() =>
        Ui.InputGroup[
            Ui.InputGroupInput.Bind(Bind!).Type(InputType.Text).Id(ControlId).Autocomplete("off").Data("rask-day-typed", ""),
            Ui.InputGroupAddon.InlineEnd[
                Ui.Popover.Open(_open).OnOpenChange(open => _open = open)[
                    Ui.PopoverTrigger[Ui.InputGroupButton.IconXs.Aria("label", RaskStrings.Get(RaskString.DateOpen, "Calendar"))[Lucide.Calendar]],
                    Ui.PopoverContent.Class("ui-day-popover").Align(Ui.Align.End).AlignOffset(-8).SideOffset(10)[
                        Ui.Calendar.Value(Current()).Id(ControlId + "-days").OnChange(Picked)]]]];

    // The calendar holds no binding of its own: a second control bound to the member takes the rule the typed day is read by out of the field's hands.
    // What it picks is committed as the field commits what it reads, so the field's rules run and a message it had goes.
    private Task Picked(T day)
    {
        _open = false;
        return Commit(day);
    }
}
