namespace Rask.Site.Kit;

/// <remarks>
///     <para>
///         shadcn's parts written out: an input group with the typed day, and the calendar in a popover beside it, both over ONE member. What is typed is read
///         as its reader writes a day (<c>2025. 06. 01.</c>, <c>20250601</c>, <c>06.01</c>) and what cannot be read is said under the field, ahead of any rule of
///         the form's own; a day picked from the calendar is the one saved.
///     </para>
/// </remarks>
public sealed partial class DatePickerInputExample : Component
{
    private DateOnly? Day { get; set; } = new(2025, 6, 1);

    private bool Open { get; set; }

    protected override Component? Render() =>
        Ui.Field.Class("mx-auto w-48")[
            Ui.FieldLabel.For("date-required")["Subscription Date"],
            Ui.InputGroup[
                Ui.InputGroupInput.Bind(() => Day).Type(InputType.Text).Id("date-required").Placeholder("June 01, 2025").Autocomplete("off").Data("rask-day-typed", ""),
                Ui.InputGroupAddon.InlineEnd[
                    Ui.Popover.Open(Open).OnOpenChange(open => Open = open)[
                        Ui.PopoverTrigger[Ui.InputGroupButton.IconXs.Id("date-picker").Aria("label", "Select date")[Lucide.Calendar]],
                        Ui.PopoverContent.Class("w-auto overflow-hidden p-0").Align(Ui.Align.End).AlignOffset(-8).SideOffset(10)[Ui.Calendar.Bind(() => Day).AfterBind(_ => Open = false)]
                    ]
                ]
            ]
        ];
}
