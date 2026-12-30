namespace Parcels.Docs;

public sealed partial class DatePickerDemoExample : Component
{
    protected override Component? Render() =>
        Ui.DatePicker.Class("w-[212px]");
}
