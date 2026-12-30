namespace Parcels.Docs;

public sealed partial class CalendarWeekNumbersExample : Component
{
    private DateOnly? Day { get; set; } = new(Clock.Today.Year, 1, 12);

    protected override Component? Render() =>
        Ui.Card.Class("mx-auto w-fit p-0")[
            Ui.CardContent.Class("p-0")[
                Ui.Calendar.Bind(() => Day).ShowWeekNumber()
            ]
        ];
}
