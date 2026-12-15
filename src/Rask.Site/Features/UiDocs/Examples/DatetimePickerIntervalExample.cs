namespace Rask.Site.Features.UiDocs.Examples;

public sealed partial class DatetimePickerIntervalExample : Component
{
    protected override Component? Render() =>
        Div.Class("max-w-xs")[Ui.DatetimePicker.Value(default(DateTime)).Interval(15).OpenTo(new TimeOnly(9, 0))];
}
