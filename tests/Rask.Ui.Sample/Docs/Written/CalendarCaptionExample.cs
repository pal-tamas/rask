namespace Parcels.Docs;

public sealed partial class CalendarCaptionExample : Component
{
    protected override Component? Render() =>
        Ui.Calendar.Dropdown().Class("rounded-lg border");
}
