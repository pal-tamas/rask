namespace Rask.Shadcn;

/// <summary>What an accordion's item tells its heading.</summary>
internal sealed record AccordionItemScope(bool Disabled)
{
    internal static AccordionItemScope? Here => Context.Get<AccordionItemScope>();
}
