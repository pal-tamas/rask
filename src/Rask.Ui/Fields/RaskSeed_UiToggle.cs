#pragma warning disable CA1707, S101, IDE1006, MA0048 // the generated seeds' names, which these halves only extend
namespace Rask;

/// <summary>What <c>Ui.Toggle</c> starts with.</summary>
public readonly partial struct RaskSeed_UiToggle
{
    /// <summary>Its <c>data-*</c>.</summary>
    public UiToggle Data(params ReadOnlySpan<(string Name, string? Value)> pairs) => ((UiToggle)this).Data(pairs);

    /// <summary>Its <c>aria-*</c>.</summary>
    public UiToggle Aria(params ReadOnlySpan<(string Name, string? Value)> pairs) => ((UiToggle)this).Aria(pairs);
}
