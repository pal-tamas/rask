#pragma warning disable CA1707, S101, IDE1006, MA0048 // the generated seeds' names, which these halves only extend

namespace Rask;

/// <summary>What <c>Ui.Checkbox</c> starts with.</summary>
public readonly partial struct RaskSeed_UiCheckbox
{
    /// <summary>Its <c>data-*</c>.</summary>
    public UiCheckbox Data(params ReadOnlySpan<(string Name, string? Value)> pairs) => ((UiCheckbox)this).Data(pairs);

    /// <summary>Its <c>aria-*</c>.</summary>
    public UiCheckbox Aria(params ReadOnlySpan<(string Name, string? Value)> pairs) => ((UiCheckbox)this).Aria(pairs);
}
