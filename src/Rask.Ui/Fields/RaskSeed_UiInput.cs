#pragma warning disable CA1707, S101, IDE1006, MA0048 // the generated seeds' names, which these halves only extend

namespace Rask;

/// <summary>What <c>Ui.Input</c> starts with.</summary>
public readonly partial struct RaskSeed_UiInput
{
    /// <summary>Its <c>data-*</c>.</summary>
    public UiInput Data(params ReadOnlySpan<(string Name, string? Value)> pairs) => ((UiInput)this).Data(pairs);

    /// <summary>Its <c>aria-*</c>.</summary>
    public UiInput Aria(params ReadOnlySpan<(string Name, string? Value)> pairs) => ((UiInput)this).Aria(pairs);
}
