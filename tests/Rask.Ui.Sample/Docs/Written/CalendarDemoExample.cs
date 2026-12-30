namespace Parcels.Docs;

public sealed partial class CalendarDemoExample : Component
{
    private DateOnly? Day { get; set; } = Clock.Today;

    protected override Component? Render() =>
        Ui.Calendar.Bind(() => Day).Dropdown().Class("rounded-lg border");
}
