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

    /// <summary>A hidden field a script of the runtime writes in, and what the page does with it. <paramref name="field" /> is the mark the script finds it by.</summary>
    internal static HTMLInputElement<string> Hears(string field, Func<string, ValueTask> heard) =>
        Markup.Input.Value(string.Empty).Type(InputType.Hidden).Data((field, ""), ("rask-unguarded", "")).OnChange(new Callback<string>(heard));

    /// <summary><paramref name="element" /> with the attributes the call site wrote, over its own.</summary>
    internal static T Given<T>(T element, IReadOnlyDictionary<string, string?>? attributes)
        where T : Element => attributes is null ? element : element.Attributes(Pairs.Over(attributes, element.Attributes));

    internal static T Said<T>(T element, string? slot, string? look, ReadOnlySpan<(string Name, string? Value)> marks, IReadOnlyDictionary<string, string?>? over = null)
        where T : Element => element.Class(look)
            .Data(Pairs.With(over, [.. (element.Data ?? Pairs.None).Select(static mark => (mark.Key, mark.Value)), (slot is null ? "" : "slot", slot), .. marks]));

    /// <summary>A value as a reader reads it: a number with the marks of their language, to three places at most.</summary>
    internal static string? Words(object? value) => value is IFormattable number and not (DateTime or DateOnly or DateTimeOffset or TimeOnly) ? number.ToString("#,0.###", CultureInfo.CurrentCulture) : value?.ToString();

    internal static string? Joined(string? first, string? second, string between) => (first, second) switch
    {
        (null, _) => second,
        (_, null) => first,
        _ => first + between + second,
    };
}
