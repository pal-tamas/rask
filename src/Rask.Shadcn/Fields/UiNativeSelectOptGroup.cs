namespace Rask.Shadcn;

/// <summary>shadcn's <c>NativeSelectOptGroup</c>: options under one heading.</summary>
public sealed partial class UiNativeSelectOptGroup : Component
{
    /// <summary>The heading.</summary>
    public string? Label { get; set; }

    /// <summary>Whether none of them can be chosen.</summary>
    public bool? Disabled { get; set; }

    /// <summary>Classes for it.</summary>
    public string? Class { get; set; }

    internal HTMLOptGroupElement Plain() => (HTMLOptGroupElement)Markup.Optgroup.Label(Label).Disabled(Disabled == true).Class(Look.NativeSelectOptGroup, Class).Data("slot", "native-select-optgroup")[UiNativeSelect.Options(Children)];

    /// <inheritdoc />
    protected override Component? Render() => Plain();
}
