namespace Rask;

/// <summary>shadcn's <c>NativeSelectOption</c>.</summary>
public sealed partial class UiNativeSelectOption : Component
{
    /// <summary>What is chosen with it.</summary>
    public string? Value { get; set; }

    /// <summary>Whether it can't be chosen.</summary>
    public bool? Disabled { get; set; }

    /// <summary>Its <c>data-*</c>.</summary>
    public IReadOnlyDictionary<string, string?>? Data { get; set; }

    /// <summary>Any other attribute of it: <c>.Attributes(("title", "Said on hover"))</c>.</summary>
    public IReadOnlyDictionary<string, string?>? Attributes { get; set; }

    /// <summary>Classes for it.</summary>
    public string? Class { get; set; }

    internal HTMLOptionElement Plain() => (HTMLOptionElement)Drawn(Option.Value(Value).Disabled(Disabled == true).Data(Data ?? Pairs.None).Attributes(Attributes), Class)[Children ?? []];

    /// <inheritdoc />
    protected override Component? Render() => Plain();
}
