using Rask.Values;

namespace Rask.Site.Features;

// One property, two date pickers under one label: the range's own rules say a last day before the first, and the
// holiday's two-week rule, under the second picker. What is booked reads its days, whether it lies in this month and
// this quarter, and whether it takes in today.
public sealed partial class DateRangeDemo : Component
{
    private readonly HolidayModel _model = new();
    private HolidayDates? _booked;

    protected override Component? Render() =>
    [
        Form.Model(_model).OnSubmit(m => _booked = m.Holiday).ConfirmLeave(false).Class("flex flex-col gap-3")[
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
                        P["Inside this month: " + Says(Inside(DateRange.Month(Clock.Today.Year, Clock.Today.Month), holiday)) + "."],
                        P["Inside this quarter: " + Says(Inside(DateRange.Quarter(Clock.Today.Year, ((Clock.Today.Month - 1) / 3) + 1), holiday)) + "."],
                        P["Takes in today: " + Says(holiday.Contains(Clock.Today)) + "."]
                    ]
                ]
            ]
    ];

    private static bool Inside(DateRange outer, DateRange inner) => outer.Contains(inner.From) && outer.Contains(inner.To);

    private static string Says(bool yes) => yes ? "yes" : "no";

    public sealed class HolidayModel
    {
        public HolidayDates? Holiday { get; set; }
    }
}
