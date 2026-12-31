namespace Rask;

/// <summary>shadcn's <c>AccordionTrigger</c>: the heading that opens its item.</summary>
public sealed partial class UiAccordionTrigger : UiPart
{
    private protected override void Say(Dictionary<string, string?> data, Dictionary<string, string?> aria)
    {
        if (AccordionItemScope.Here is { Disabled: true })
        {
            aria["disabled"] = "true";
            TabIndex ??= -1;
        }
    }
}
