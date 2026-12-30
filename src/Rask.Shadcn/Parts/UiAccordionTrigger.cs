namespace Rask.Shadcn;

/// <summary>shadcn's <c>AccordionTrigger</c>: the heading that opens its item.</summary>
public sealed partial class UiAccordionTrigger : UiPart
{
    /// <inheritdoc />
    protected override string? TagName => "summary";

    private protected override string Slot => "accordion-trigger";

    private protected override string? Look => Shadcn.Look.AccordionTrigger;

    private protected override void Say(Dictionary<string, string?> data, Dictionary<string, string?> aria)
    {
        if (AccordionItemScope.Here is { Disabled: true })
        {
            aria["disabled"] = "true";
            TabIndex ??= -1;
        }
    }

    /// <inheritdoc />
    internal override Component?[]? ChildrenArray => null; // what is written is not all it draws

    /// <inheritdoc />
    protected override IEnumerable<Component?> RenderChildren() =>
    [
        .. base.RenderChildren(),
        Lucide.ChevronDown.Class(Shadcn.Look.AccordionTriggerIcon).Data("slot", "accordion-trigger-icon"),
        Lucide.ChevronUp.Class(Shadcn.Look.AccordionTriggerIcon4).Data("slot", "accordion-trigger-icon"),
    ];
}
