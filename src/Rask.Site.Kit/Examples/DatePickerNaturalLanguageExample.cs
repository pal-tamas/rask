using System.Globalization;

namespace Rask.Site.Kit;

public sealed partial class DatePickerNaturalLanguageExample : Component
{
    private string? Words { get; set; } = "In 2 days";

    private DateOnly? Day { get; set; } = Clock.Today.AddDays(2);

    private bool Open { get; set; }

    protected override Component? Render() =>
        Ui.Field.Class("mx-auto max-w-xs")[
            Ui.FieldLabel["Schedule Date"],
            Ui.InputGroup[
                Ui.InputGroupInput.Bind(() => Words).Live().AfterBind(typed => Day = Read(typed) ?? Day).Placeholder("Tomorrow or next week"),
                Ui.InputGroupAddon.InlineEnd[
                    Ui.Popover.Open(Open).OnOpenChange(open => Open = open)[
                        Ui.PopoverTrigger[Ui.InputGroupButton.IconXs.Aria("label", "Select date")[Lucide.Calendar]],
                        Ui.PopoverContent.Class("w-auto overflow-hidden p-0").Align(Ui.Align.End).SideOffset(8)[Ui.Calendar.Value(Day).OnChange(Picked).Dropdown()]
                    ]
                ]
            ],
            Div.Class("px-1 text-sm text-muted-foreground")["Your post will be published on ", Span.Class("font-medium")[$"{Day:MMMM dd, yyyy}"], "."]
        ];

    private void Picked(DateOnly? day) => (Day, Words, Open) = (day, $"{day:MMMM dd, yyyy}", false);

    // "tomorrow", "next week", "in 3 weeks", or a day.
    private static DateOnly? Read(string? words) => words?.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries) switch
    {
        ["today"] => Clock.Today,
        ["tomorrow"] => Clock.Today.AddDays(1),
        ["next", "week"] => Clock.Today.AddDays(7),
        ["in", var count, "day" or "days"] when int.TryParse(count, CultureInfo.CurrentCulture, out var days) => Clock.Today.AddDays(days),
        ["in", var count, "week" or "weeks"] when int.TryParse(count, CultureInfo.CurrentCulture, out var weeks) => Clock.Today.AddDays(7 * weeks),
        _ => DateOnly.TryParse(words, CultureInfo.CurrentCulture, out var day) ? day : null,
    };
}
