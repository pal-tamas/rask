using Rask.Values;

namespace Rask.Site.Features;

// One property, two date pickers under one label: the range's own rules say a last day before the first, and the
// holiday's two-week rule, under the second picker. What is booked reads its days, the month and quarter it falls in
// and whether it takes in New Year's Eve.
public sealed partial class DateRangeDemo : Component
{
    private static readonly DateRange December = DateRange.Month(2026, 12);
    private static readonly DateRange LastQuarter = DateRange.Quarter(2026, 4);
    private static readonly DateOnly NewYearsEve = new(2026, 12, 31);

    private readonly HolidayModel _model = new();
    private HolidayDates? _booked;

    protected override Component? Render() =>
    [
        Form.Model(_model).OnSubmit(m => _booked = m.Holiday).Class("flex flex-col gap-3")[
            Ui.Field.Bind(() => _model.Holiday).Label("Holiday"),
            Div[
                Ui.Button.Primary.Icon(Ui.IconName.CheckCircle).Submit["Book"]
            ]
        ],
        _booked is not { } holiday
            ? null
            : Div.Class("mt-3").Data("testid", "v-holiday-booked")[
                Ui.Callout.Success.Icon(Ui.IconName.CheckCircle).Role("status")[
                    Ui.CalloutText[
                        P["Booked " + holiday + ": " + holiday.Days + " days."],
                        P["Starts in December 2026: " + Says(December.Contains(holiday.From)) + "."],
                        P["Inside Q4 2026: " + Says(LastQuarter.Contains(holiday.From) && LastQuarter.Contains(holiday.To)) + "."],
                        P["Takes in New Year's Eve: " + Says(holiday.Contains(NewYearsEve)) + "."]
                    ]
                ]
            ]
    ];

    private static string Says(bool yes) => yes ? "yes" : "no";

    public sealed class HolidayModel
    {
        public HolidayDates? Holiday { get; set; }
    }
}
