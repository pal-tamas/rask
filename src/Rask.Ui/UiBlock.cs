namespace Rask;

/// <summary>What a part of several elements takes of the one that stands for it.</summary>
/// <remarks>A class at the call site wins over the part's own, whatever it says: <c>Ui.Button.Class("w-full")</c>.</remarks>
public abstract partial class UiBlock : Component
{
    /// <summary>Its id.</summary>
    public string? Id { get; set; }

    /// <summary>Classes for it.</summary>
    public string? Class { get; set; }

    /// <summary>Its inline style.</summary>
    public string? Style { get; set; }

    /// <summary>Its <c>data-*</c>.</summary>
    public IReadOnlyDictionary<string, string?>? Data { get; set; }

    /// <summary>Its <c>aria-*</c>.</summary>
    public IReadOnlyDictionary<string, string?>? Aria { get; set; }

    /// <summary>Any other attribute of it: <c>.Attributes(("title", "Said on hover"))</c>.</summary>
    public IReadOnlyDictionary<string, string?>? Attributes { get; set; }

    /// <summary>The <c>&lt;div&gt;</c> that stands for it.</summary>
    private protected HTMLDivElement Box(string slot, string? look, params ReadOnlySpan<(string Name, string? Value)> marks) =>
        Div.Id(Id).Class(look, Class).Style(Style).Aria(Aria).Attributes(Attributes).Data(Pairs.With(Data, [("slot", slot), .. marks]));

    /// <summary><paramref name="element" />, standing for the part: shadcn's slot, class and marks over what its piece does, and over them what the call site says.</summary>
    private protected T Box<T>(T element, string? slot, string? look, params ReadOnlySpan<(string Name, string? Value)> marks)
        where T : Element => Frame(element, slot, Kit.Joined(look, Class, " "), marks);

    /// <summary>The same for a part whose <c>Class</c> is for an element inside it.</summary>
    private protected T Frame<T>(T element, string? slot, string? look, params ReadOnlySpan<(string Name, string? Value)> marks)
        where T : Element
    {
        var names = Aria is null ? element.Aria : Pairs.With(Aria, [.. (element.Aria ?? Pairs.None).Select(static name => (name.Key, name.Value))]);
        element = Kit.Given(element.Id(Id ?? element.Id).Style(Kit.Joined(element.Style, Style, ";")), Attributes);
        return Kit.Said(names is null ? element : element.Aria(names), slot, look, marks, Data);
    }

    /// <summary>
    ///     What is written in a part that opens or closes something, as that part: with its slot and class, and what its press asks for. It is said of the
    ///     element itself, once however often this part is drawn again.
    /// </summary>
    private protected Element Opener(Element element, string slot, string? look, string? style, (string Name, string? Value)[] asks)
    {
        var names = Aria is null ? element.Aria : Pairs.With(Aria, [.. (element.Aria ?? Pairs.None).Select(static name => (name.Key, name.Value))]);
        (element as IPressable)?.IsPressed();
        var (more, own) = (New(element.Class, look), New(element.Class, Class));
        if (Children?.Contains(element) == true)
        {
            // Its chain has ended, where the page wrote it: a step would begin a new list of classes.
            element.Class = Kit.Joined(Kit.Joined(element.Class, more, " "), own, " ");
        }
        else if ((more ?? own) is not null)
        {
            element = element.Class(more, own);
        }

        element = element.Id(Id ?? element.Id)
            .Style(Kit.Joined(Kit.Joined(element.Style, New(element.Style, style), ";"), New(element.Style, Style), ";"))
            .Data(Pairs.With(Pairs.With(element.Data, ("slot", slot)), [.. (Data ?? Pairs.None).Select(static mark => (mark.Key, mark.Value))]))
            .Attributes(Pairs.Over(Attributes, Pairs.With(Pairs.Of(asks), [.. (element.Attributes ?? Pairs.None).Where(a => !asks.Any(ask => string.Equals(ask.Name, a.Key, StringComparison.Ordinal))).Select(static a => (a.Key, a.Value))])));
        return names is null ? element : element.Aria(names);

        static string? New(string? said, string? more) => more is not null && said?.Contains(more, StringComparison.Ordinal) == true ? null : more;
    }
}
