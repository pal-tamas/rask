namespace Rask.Shadcn;

/// <summary>What a collapsible shares with its trigger and its content.</summary>
internal sealed record CollapsibleScope(string ContentId, bool Open, bool Disabled, Func<Task> Turn)
{
    internal static CollapsibleScope? Here => Context.Get<CollapsibleScope>();
}
