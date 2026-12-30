namespace Rask;

/// <summary>The element of a part that opens or closes something: the one written inside, or an outlined button around its words.</summary>
internal static class TriggerButton
{
    internal static Element Of(IEnumerable<Component?>? written)
    {
        Component?[] children = [.. written ?? []];
        return children switch
        {
            [Element own and not UiDrawing] => own,
            [UiInputGroupButton own] => own.Plain(),
            _ => (UiButton)Ui.Button.Outline[children],
        };
    }

    /// <summary><paramref name="element" /> as the part of <paramref name="slot" />, with what its press asks for.</summary>
    internal static Element Asked(Element element, string slot, (string Name, string? Value)[] asks, string? style = null)
    {
        if (element is UiButton button)
        {
            button.Drawn(slot, button.Over).Asking(asks);
        }
        else
        {
            element.Data = Pairs.With(element.Data, ("slot", slot));
            element.Attributes = Pairs.With(Pairs.Of(asks), [.. (element.Attributes ?? Pairs.None).Where(a => !asks.Any(ask => string.Equals(ask.Name, a.Key, StringComparison.Ordinal))).Select(static a => (a.Key, a.Value))]);
        }

        if (style is not null && element.Style?.Contains(style, StringComparison.Ordinal) != true)
        {
            element.Style = element.Style is { } said ? said + ";" + style : style;
        }

        (element as IPressable)?.IsPressed();
        BuilderRuntime.MarkChanged(element);
        return element;
    }
}
