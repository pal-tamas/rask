namespace Rask;

// By steps, never by property: what no step said of an element is taken off it as its chain ends.
/// <summary>How a generated drawing says what shadcn says of an element, over what its piece does to it.</summary>
internal static class Kit
{
    /// <summary>An element inside a part.</summary>
    internal static T Part<T>(T element, string? slot, string? look, params ReadOnlySpan<(string Name, string? Value)> marks)
        where T : Element => Said(element, slot, look, marks);

    /// <summary>The element of a part that opens or closes something: the one written inside, or a plain button around its words.</summary>
    internal static Element Written(IEnumerable<Component?>? children, Element? around = null)
    {
        Component?[] all = [.. children ?? []];
        return all switch
        {
            [Element own and not UiDrawing] => own,
            _ => (Element)(around ?? Markup.Button.Type(Rask.Core.ButtonType.Button))[all],
        };
    }

    /// <summary>What is written in a part that is pressed, as that part: with all the part was told, and what its press asks for. Said of it once, however often the part is drawn again.</summary>
    internal static Element Pressed(IEnumerable<Component?> children, ComponentProps props, (string Name, string? Value)[] asks)
    {
        var element = Written(children);
        (element as IPressable)?.IsPressed();
        var own = props.Class is { } more && element.Class?.Contains(more, StringComparison.Ordinal) != true ? Joined(element.Class, more, " ") : element.Class;
        element = element.With(props).Attributes(Pairs.With(props.Attributes, asks));
        element.Class = own;
        return element;
    }

    /// <summary><paramref name="element" />, which can't be pressed where <paramref name="off" /> says so.</summary>
    internal static Element Off(Element element, bool off)
    {
        if (off && element is UiButtonBase button)
        {
            button.Disabled = true;
            BuilderRuntime.MarkChanged(button);
        }

        return off && element is HTMLButtonElement plain ? plain.Disabled(true) : element;
    }

    /// <summary>The attributes a piece asks of the button that is pressed. Asked again with another answer, the last one holds.</summary>
    internal static T Asking<T>(T element, params ReadOnlySpan<(string Name, string? Value)> asks)
        where T : Element
    {
        var all = new Dictionary<string, string?>(element.Attributes ?? Pairs.None, StringComparer.Ordinal);
        foreach (var (name, value) in asks)
        {
            all[name] = value;
        }

        return element.Attributes(all);
    }

    internal static T Said<T>(T element, string? slot, string? look, ReadOnlySpan<(string Name, string? Value)> marks, IReadOnlyDictionary<string, string?>? over = null)
        where T : Element => element.Class(look)
            .Data(Pairs.With(over, [.. (element.Data ?? Pairs.None).Select(static mark => (mark.Key, mark.Value)), (slot is null ? "" : "slot", slot), .. marks]));

    internal static string? Joined(string? first, string? second, string between) => (first, second) switch
    {
        (null, _) => second,
        (_, null) => first,
        _ => first + between + second,
    };
}
