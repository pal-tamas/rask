namespace Parcels.Docs;

public sealed partial class CalendarBasicExample : Component
{
    protected override Component? Render() =>
        Ui.Calendar.Class("rounded-lg border");
}
