namespace Rask;

/// <summary>Where a part that opens something finds what opens it: anywhere in what the page wrote inside it, as a title or a description is found.</summary>
internal static class KitTriggers
{
    /// <summary>
    ///     The first <typeparamref name="T" /> written among <paramref name="parts" /> or inside them, not counting what stands inside another
    ///     dialog, popup or card: that one's own. A trigger that a component draws only when it renders is not written yet, and is not found.
    /// </summary>
    internal static T? Find<T>(IEnumerable<Component?> parts)
        where T : Component
    {
        foreach (var part in parts)
        {
            if (part is T found)
            {
                return found;
            }

            if (part is null or UiModal or UiPopup or UiHoverCard)
            {
                continue;
            }

            if (Find<T>(part.Children ?? []) is { } inside)
            {
                return inside;
            }
        }

        return null;
    }
}
