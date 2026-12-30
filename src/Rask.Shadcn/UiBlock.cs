namespace Rask.Shadcn;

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
}
