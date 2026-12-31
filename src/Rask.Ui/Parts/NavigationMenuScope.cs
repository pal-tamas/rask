namespace Rask;

/// <summary>What a navigation menu tells the panels its items open: which edge of the item each lines up with.</summary>
internal sealed record NavigationMenuScope(Ui.Align Align)
{
    /// <summary>The panel to be drawn in the box around it.</summary>
    internal Component? Panel { get; init; }

    internal static NavigationMenuScope? Here => Context.Get<NavigationMenuScope>();
}
