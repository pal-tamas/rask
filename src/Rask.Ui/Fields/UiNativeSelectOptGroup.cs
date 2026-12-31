namespace Rask;

/// <summary>shadcn's <c>NativeSelectOptGroup</c>: options under one heading.</summary>
public sealed partial class UiNativeSelectOptGroup : Component
{
    /// <summary>The heading.</summary>
    public string? Label { get; set; }

    /// <summary>Whether none of them can be chosen.</summary>
    public bool? Disabled { get; set; }

    /// <summary>Its <c>data-*</c>.</summary>
    public IReadOnlyDictionary<string, string?>? Data { get; set; }

    /// <summary>Any other attribute of it: <c>.Attributes(("title", "Said on hover"))</c>.</summary>
    public IReadOnlyDictionary<string, string?>? Attributes { get; set; }

    /// <summary>Classes for it.</summary>
    public string? Class { get; set; }

    internal HTMLOptGroupElement Plain() => (HTMLOptGroupElement)Drawn(Markup.Optgroup.Label(Label).Disabled(Disabled == true).Data(Data ?? Pairs.None).Attributes(Attributes), Class)[UiNativeSelect.Options(Children)];

    /// <inheritdoc />
    protected override Component? Render() => Plain();
}
