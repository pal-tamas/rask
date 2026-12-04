namespace Rask.Site.Features.UiDocs.Examples;

public sealed partial class DatetimePickerOpenToExample : Component
{
    private static readonly DateOnly Today = Clock.Today;

    // The first of next month, at nine.
    private static readonly DateTime NextMonth = new DateOnly(Today.Year, Today.Month, 1).AddMonths(1).ToDateTime(new TimeOnly(9, 0));

    protected override Component? Render() =>
        Div.Class("max-w-xs space-y-4")[
            Ui.DatetimePicker.Value(default(DateTime)).OpenTo(NextMonth),
            Ui.DatetimePicker.Value(default(DateTime)).OpenTo(new TimeOnly(9, 0))
        ];
}
