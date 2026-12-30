using System.Globalization;

namespace Rask.Site.Kit;

public sealed partial class DatePickerInputExample : Component
{
    private DateOnly? Day { get; set; } = new(2025, 6, 1);

    private string? Typed { get; set; } = "June 01, 2025";

    private bool Open { get; set; }

    protected override Component? Render() =>
        Ui.Field.Class("mx-auto w-48")[
            Ui.FieldLabel.For("date-required")["Subscription Date"],
            Ui.InputGroup[
                Ui.InputGroupInput.Bind(() => Typed).Live().AfterBind(typed => Day = DateOnly.TryParse(typed, CultureInfo.CurrentCulture, out var day) ? day : Day).Id("date-required").Placeholder("June 01, 2025"),
                Ui.InputGroupAddon.InlineEnd[
                    Ui.Popover.Open(Open).OnOpenChange(open => Open = open)[
                        Ui.PopoverTrigger[Ui.InputGroupButton.IconXs.Id("date-picker").Aria("label", "Select date")[Lucide.Calendar]],
                        Ui.PopoverContent.Class("w-auto overflow-hidden p-0").Align(Ui.Align.End).AlignOffset(-8).SideOffset(10)[Ui.Calendar.Value(Day).OnChange(Picked)]
                    ]
                ]
            ]
        ];

    private void Picked(DateOnly? day) => (Day, Typed, Open) = (day, $"{day:MMMM dd, yyyy}", false);
}
