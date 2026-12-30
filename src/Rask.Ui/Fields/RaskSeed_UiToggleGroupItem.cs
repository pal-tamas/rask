#pragma warning disable CA1707, S101, IDE1006, MA0048 // the generated seeds' names, which these halves only extend
namespace Rask;

/// <summary>What <c>Ui.ToggleGroupItem</c> starts with.</summary>
public readonly partial struct RaskSeed_UiToggleGroupItem
{
    /// <summary>Its <c>data-*</c>.</summary>
    public UiToggleGroupItem Data(params ReadOnlySpan<(string Name, string? Value)> pairs) => ((UiToggleGroupItem)this).Data(pairs);

    /// <summary>Its <c>aria-*</c>.</summary>
    public UiToggleGroupItem Aria(params ReadOnlySpan<(string Name, string? Value)> pairs) => ((UiToggleGroupItem)this).Aria(pairs);
}
