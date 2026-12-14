namespace Rask.Site.Features.UiDocs.Examples;

public sealed partial class DatetimePickerMinMaxExample : Component
{
    // From today's opening, not this minute: the published page is the same however many minutes apart two publishes run.
    private readonly DateTime _opens = Clock.Today.ToDateTime(new TimeOnly(9, 0));

    protected override Component? Render() =>
        Div.Class("max-w-xs")[Ui.DatetimePicker.Value(default(DateTime)).OpenTo(new TimeOnly(9, 0)).Min(_opens).Max(_opens.Date.AddDays(14).AddHours(17))];
}
