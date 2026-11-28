namespace Rask.Site.Features.UiDocs.Examples;

public sealed partial class CalendarMaxExample : Component
{
    protected override Component? Render() =>
        Ui.Calendar.Value(default(DateOnly)).Max(Clock.Today).Class("w-fit");
}
