namespace Rask.Site.Features.UiDocs.Examples;

public sealed partial class DatetimePickerCalendarExample : Component
{
    protected override Component? Render() =>
        Div.Class("max-w-xs")[Ui.DatetimePicker.Value(default(DateTime)).OpenTo(new TimeOnly(9, 0)).WithToday().SelectableHeader().WeekNumbers()];
}
