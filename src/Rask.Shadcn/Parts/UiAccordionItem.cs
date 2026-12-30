namespace Rask.Shadcn;

/// <summary>shadcn's <c>AccordionItem</c>: a heading and what it opens.</summary>
public sealed partial class UiAccordionItem : UiBlock
{
    /// <summary>What the accordion calls it.</summary>
    public string? Value { get; set; }

    /// <summary>Whether it can't be opened or closed.</summary>
    public bool? Disabled { get; set; }

    /// <inheritdoc />
    protected override Component? Render()
    {
        var scope = AccordionScope.Here;
        return Details.Id(Id).Class(Look.AccordionItem, Class).Style(Style).Aria(Aria).Name(scope?.Group).Open(Value is not null && scope?.Open.Contains(Value, StringComparer.Ordinal) == true)
            .Data(Pairs.With(Data, ("slot", "accordion-item"), Pairs.When(Disabled == true, "disabled", "")))[
            Context.Provide(new AccordionItemScope(Disabled == true))[Children ?? []]
        ];
    }
}
