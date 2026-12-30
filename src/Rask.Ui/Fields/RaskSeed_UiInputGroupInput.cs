#pragma warning disable CA1707, S101, IDE1006, MA0048 // the generated seeds' names, which these halves only extend

namespace Rask;

/// <summary>What <c>Ui.InputGroupInput</c> starts with.</summary>
public readonly partial struct RaskSeed_UiInputGroupInput
{
    /// <summary>Its <c>data-*</c>.</summary>
    public UiInputGroupInput Data(params ReadOnlySpan<(string Name, string? Value)> pairs) => ((UiInputGroupInput)this).Data(pairs);

    /// <summary>Its <c>aria-*</c>.</summary>
    public UiInputGroupInput Aria(params ReadOnlySpan<(string Name, string? Value)> pairs) => ((UiInputGroupInput)this).Aria(pairs);
}
