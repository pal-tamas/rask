namespace Rask.Site.Features.UiDocs.Examples;

public sealed partial class DatetimePickerRangeLimitsExample : Component
{
    protected override Component? Render() =>
        Div.Class("max-w-xs")[Ui.DatetimePicker.Range.Value(default(UiDateTimeRange)).OpenTo(new TimeOnly(9, 0)).MaxRange(7)];
}
