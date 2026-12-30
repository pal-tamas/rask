#pragma warning disable CA1707, S101, IDE1006, MA0048 // the generated seeds' names, which these halves only extend

namespace Rask;

/// <summary>What <c>Ui.InputGroupTextarea</c> starts with.</summary>
public readonly partial struct RaskSeed_UiInputGroupTextarea
{
    /// <summary>Its <c>data-*</c>.</summary>
    public UiInputGroupTextarea Data(params ReadOnlySpan<(string Name, string? Value)> pairs) => ((UiInputGroupTextarea)this).Data(pairs);

    /// <summary>Its <c>aria-*</c>.</summary>
    public UiInputGroupTextarea Aria(params ReadOnlySpan<(string Name, string? Value)> pairs) => ((UiInputGroupTextarea)this).Aria(pairs);
}
