namespace Parcels.Docs;

public sealed partial class CalendarPresetsExample : Component
{
    private static readonly (string Label, int Days)[] Presets = [("Today", 0), ("Tomorrow", 1), ("In 3 days", 3), ("In a week", 7), ("In 2 weeks", 14)];

    private DateOnly? Day { get; set; } = new(Clock.Today.Year, 2, 12);

    protected override Component? Render() =>
        Ui.Card.Sm.Class("mx-auto w-fit max-w-[300px]")[
            Ui.CardContent[
                Ui.Calendar.Bind(() => Day).FixedWeeks().Class("p-0 [--cell-size:--spacing(9.5)]")
            ],
            Ui.CardFooter.Class("flex flex-wrap gap-2 border-t")[
                Presets.Select(preset => Ui.Button.Key(preset.Days).Outline.Sm.Class("flex-1").OnClick(() => { Day = Clock.Today.AddDays(preset.Days); })[preset.Label])
            ]
        ];
}
