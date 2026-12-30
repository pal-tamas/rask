namespace Parcels.Docs;

public sealed partial class DatePickerBasicExample : Component
{
    private DateOnly? Day { get; set; }

    protected override Component? Render() =>
        Ui.Field.Class("mx-auto w-44")[Ui.FieldLabel["Date"], Ui.DatePicker.Bind(() => Day)];
}
