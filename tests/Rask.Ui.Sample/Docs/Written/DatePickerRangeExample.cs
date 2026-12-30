using Rask.Values;

namespace Parcels.Docs;

public sealed partial class DatePickerRangeExample : Component
{
    private DateRange? Days { get; set; } = new(new DateOnly(Clock.Today.Year, 1, 20), new DateOnly(Clock.Today.Year, 2, 9));

    protected override Component? Render() =>
        Ui.Field.Class("mx-auto w-60")[Ui.FieldLabel["Date Picker Range"], Ui.DatePicker.Bind(() => Days)];
}
