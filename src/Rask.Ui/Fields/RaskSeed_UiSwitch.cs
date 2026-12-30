#pragma warning disable CA1707, S101, IDE1006, MA0048 // the generated seeds' names, which these halves only extend

namespace Rask;

/// <summary>What <c>Ui.Switch</c> starts with.</summary>
public readonly partial struct RaskSeed_UiSwitch
{
    /// <summary>Its <c>data-*</c>.</summary>
    public UiSwitch Data(params ReadOnlySpan<(string Name, string? Value)> pairs) => ((UiSwitch)this).Data(pairs);

    /// <summary>Its <c>aria-*</c>.</summary>
    public UiSwitch Aria(params ReadOnlySpan<(string Name, string? Value)> pairs) => ((UiSwitch)this).Aria(pairs);
}
