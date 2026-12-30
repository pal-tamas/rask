namespace Parcels.Docs;

public sealed partial class CalendarTimeExample : Component
{
    private TimeOnly From { get; set; } = new(10, 30);

    private TimeOnly To { get; set; } = new(12, 30);

    private DateOnly? Day { get; set; } = new(Clock.Today.Year, Clock.Today.Month, 12);

    protected override Component? Render() =>
        Ui.Card.Sm.Class("mx-auto w-fit")[
            Ui.CardContent[Ui.Calendar.Bind(() => Day).Class("p-0")],
            Ui.CardFooter.Class("border-t bg-card")[
                Ui.FieldGroup[
                    Ui.Field[Ui.FieldLabel["Start Time"], Ui.InputGroup[Ui.InputGroupInput.Bind(() => From), Ui.InputGroupAddon[Lucide.Clock]]],
                    Ui.Field[Ui.FieldLabel["End Time"], Ui.InputGroup[Ui.InputGroupInput.Bind(() => To), Ui.InputGroupAddon[Lucide.Clock]]]
                ]
            ]
        ];
}
