namespace Parcels.Docs;

public sealed partial class CalendarBookedDatesExample : Component
{
    private static readonly DateOnly[] Booked = [.. Enumerable.Range(12, 15).Select(day => new DateOnly(Clock.Today.Year, 1, day))];

    private DateOnly? Day { get; set; } = new(Clock.Today.Year, 1, 6);

    protected override Component? Render() =>
        Ui.Card.Class("mx-auto w-fit p-0")[
            Ui.CardContent.Class("p-0")[
                Ui.Calendar.Bind(() => Day).Unavailable(Booked).Class("[&_td[data-disabled]_button]:line-through [&_td[data-disabled]]:opacity-100")
            ]
        ];
}
