using Rask.Values;

namespace Parcels.Docs;

public sealed partial class CalendarRangeExample : Component
{
    private DateRange? Days { get; set; } = DateRange.Create(new DateOnly(Clock.Today.Year, 1, 12), new DateOnly(Clock.Today.Year, 2, 11));

    protected override Component? Render() =>
        Ui.Calendar.Bind(() => Days).NumberOfMonths(2).Class("rounded-lg border");
}
