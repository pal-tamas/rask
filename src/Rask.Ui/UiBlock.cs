namespace Rask;

/// <summary>What a part of several elements takes of the one that stands for it.</summary>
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

    /// <summary>The <c>&lt;div&gt;</c> that stands for it.</summary>
    private protected HTMLDivElement Box(string slot, string? look, params ReadOnlySpan<(string Name, string? Value)> marks) =>
        Div.Id(Id).Class(look, Class).Style(Style).Aria(Aria).Data(Pairs.With(Data, [("slot", slot), .. marks]));

    /// <summary><paramref name="element" />, standing for the part: shadcn's slot, class and marks over what its piece does, and over them what the call site says.</summary>
    private protected T Box<T>(T element, string? slot, string? look, params ReadOnlySpan<(string Name, string? Value)> marks)
        where T : Element => Frame(element, slot, Kit.Joined(look, Class, " "), marks);

    /// <summary>The same for a part whose <c>Class</c> is for an element inside it.</summary>
    private protected T Frame<T>(T element, string? slot, string? look, params ReadOnlySpan<(string Name, string? Value)> marks)
        where T : Element
    {
        var names = Aria is null ? element.Aria : Pairs.With(Aria, [.. (element.Aria ?? Pairs.None).Select(static name => (name.Key, name.Value))]);
        element = element.Id(Id ?? element.Id).Style(Kit.Joined(element.Style, Style, ";"));
        return Kit.Said(names is null ? element : element.Aria(names), slot, look, marks, Data);
    }
}
