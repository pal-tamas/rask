using Rask.Values;

namespace Rask.Site.Kit;

public sealed partial class CalendarCustomDaysExample : Component
{
    private DateRange? Range { get; set; } = DateRange.Create(new DateOnly(Clock.Today.Year, 12, 8), new DateOnly(Clock.Today.Year, 12, 18));

    protected override Component? Render() =>
        Ui.Card.Class("mx-auto w-fit p-0")[
            Ui.CardContent.Class("p-0")[
                Ui.Calendar.Bind(() => Range).Dropdown().Class("[--cell-size:--spacing(10)] md:[--cell-size:--spacing(12)]")
                    .DayButton(day => Ui.CalendarDayButton[$"{day.Day}", Span[day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday ? "$120" : "$100"]])
            ]
        ];
}
