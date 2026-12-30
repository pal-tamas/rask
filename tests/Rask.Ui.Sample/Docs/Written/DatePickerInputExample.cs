namespace Parcels.Docs;

public sealed partial class DatePickerInputExample : Component
{
    private DateOnly? Day { get; set; } = new(2025, 6, 1);

    protected override Component? Render() =>
        Ui.Field.Class("mx-auto w-48")[Ui.FieldLabel["Subscription Date"], Ui.Input.Bind(() => Day).Placeholder("June 01, 2025")];
}
