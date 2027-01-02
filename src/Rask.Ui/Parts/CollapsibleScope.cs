namespace Rask;

/// <summary>What a collapsible shares with its trigger and its content.</summary>
internal sealed record CollapsibleScope(string ContentId, bool Open, bool Disabled)
{
    internal static CollapsibleScope? Here => Context.Get<CollapsibleScope>();
}
