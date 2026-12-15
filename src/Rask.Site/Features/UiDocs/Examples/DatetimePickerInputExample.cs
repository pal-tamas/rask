namespace Rask.Site.Features.UiDocs.Examples;

public sealed partial class DatetimePickerInputExample : Component
{
    protected override Component? Render() =>
        Div.Class("max-w-xs space-y-4")[
            Ui.DatetimePicker.Value(default(DateTime)).OpenTo(new TimeOnly(9, 0)).Time(Ui.DatetimePickerTime.Input),
            Ui.DatetimePicker.Range.Value(default(UiDateTimeRange)).OpenTo(new TimeOnly(9, 0)).Time(Ui.DatetimePickerTime.Input)
        ];
}
