namespace Rask.Shadcn;

/// <summary>shadcn's <c>AccordionContent</c>: what the heading opens. <c>Class</c> is for the box inside, as in shadcn's.</summary>
public sealed partial class UiAccordionContent : UiBlock
{
    /// <inheritdoc />
    protected override Component? Render() =>
        Div.Id(Id).Class(Look.AccordionContent).Style(Style).Aria(Aria).Data(Pairs.With(Data, ("slot", "accordion-content")))[
            Div.Class(Look.AccordionContentInner, Class)[Children ?? []]
        ];
}
