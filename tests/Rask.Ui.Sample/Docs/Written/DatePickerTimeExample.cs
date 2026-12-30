namespace Parcels.Docs;

public sealed partial class DatePickerTimeExample : Component
{
    private DateOnly? Day { get; set; }

    private TimeOnly Time { get; set; } = new(10, 30);

    protected override Component? Render() =>
        Ui.FieldGroup.Class("mx-auto max-w-xs flex-row")[
            Ui.Field[Ui.FieldLabel["Date"], Ui.DatePicker.Bind(() => Day).Placeholder("Select date").Class("w-32")[Ui.Calendar.Dropdown()]],
            Ui.Field.Class("w-32")[
                Ui.FieldLabel["Time"],
                Ui.Input.Bind(() => Time).Class("appearance-none bg-background [&::-webkit-calendar-picker-indicator]:hidden [&::-webkit-calendar-picker-indicator]:appearance-none")
            ]
        ];
}
