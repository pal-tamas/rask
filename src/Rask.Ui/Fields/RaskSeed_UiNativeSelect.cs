#pragma warning disable CA1707, S101, IDE1006, MA0048 // the generated seeds' names, which these halves only extend

namespace Rask;

/// <summary>What <c>Ui.NativeSelect</c> starts with.</summary>
public readonly partial struct RaskSeed_UiNativeSelect
{
    /// <summary>Its <c>data-*</c>.</summary>
    public UiNativeSelect Data(params ReadOnlySpan<(string Name, string? Value)> pairs) => ((UiNativeSelect)this).Data(pairs);

    /// <summary>Its <c>aria-*</c>.</summary>
    public UiNativeSelect Aria(params ReadOnlySpan<(string Name, string? Value)> pairs) => ((UiNativeSelect)this).Aria(pairs);
}
