namespace Rask.Shadcn;

/// <summary>shadcn's <c>NativeSelectOption</c>.</summary>
public sealed partial class UiNativeSelectOption : Component
{
    /// <summary>What is chosen with it.</summary>
    public string? Value { get; set; }

    /// <summary>Whether it can't be chosen.</summary>
    public bool? Disabled { get; set; }

    /// <summary>Classes for it.</summary>
    public string? Class { get; set; }

    internal HTMLOptionElement Plain() => (HTMLOptionElement)Option.Value(Value).Disabled(Disabled == true).Class(Look.NativeSelectOption, Class).Data("slot", "native-select-option")[Children ?? []];

    /// <inheritdoc />
    protected override Component? Render() => Plain();
}
