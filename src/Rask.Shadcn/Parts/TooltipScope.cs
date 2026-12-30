namespace Rask.Shadcn;

/// <summary>What a tooltip's trigger and its words share.</summary>
internal sealed record TooltipScope(PopupScope Place)
{
    internal static TooltipScope? Here => Context.Get<TooltipScope>();
}
