namespace Rask;

/// <summary>shadcn's <c>AccordionItem</c>: a heading and what it opens.</summary>
public sealed partial class UiAccordionItem : UiBlock
{
    /// <summary>What the accordion calls it.</summary>
    public string? Value { get; set; }

    /// <summary>Whether it can't be opened or closed.</summary>
    public bool? Disabled { get; set; }

    private HTMLDetailsElement Item(HTMLDetailsElement item)
    {
        var scope = AccordionScope.Here;
        return item.Name(scope?.Group).Open(Value is not null && scope?.Open.Contains(Value, StringComparer.Ordinal) == true).Data(Pairs.Of(Pairs.When(Disabled == true, "disabled", "")));
    }

    private Component Scoped(Component drawn) => Context.Provide(new AccordionItemScope(Disabled == true))[drawn];
}
