namespace Parcels.Docs;

public sealed partial class DatePickerDobExample : Component
{
    private DateOnly? Born { get; set; }

    protected override Component? Render() =>
        Ui.Field.Class("mx-auto w-44")[
            Ui.FieldLabel["Date of birth"],
            Ui.DatePicker.Bind(() => Born).Placeholder("Select date")[Ui.Calendar.Dropdown()]
        ];
}
