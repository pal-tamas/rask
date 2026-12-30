namespace Rask.Shadcn;

/// <summary>What an accordion tells its items: which are open at first, and the name that lets only one be.</summary>
internal sealed record AccordionScope(IReadOnlyList<string> Open, string? Group)
{
    internal static AccordionScope? Here => Context.Get<AccordionScope>();
}
