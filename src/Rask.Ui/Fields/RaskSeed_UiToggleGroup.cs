#pragma warning disable CA1707, S101, IDE1006, MA0048 // the generated seeds' names, which these halves only extend
namespace Rask;

/// <summary>What <c>Ui.ToggleGroup</c> starts with.</summary>
public readonly partial struct RaskSeed_UiToggleGroup
{
    /// <summary>Its <c>data-*</c>.</summary>
    public UiToggleGroup Data(params ReadOnlySpan<(string Name, string? Value)> pairs) => ((UiToggleGroup)this).Data(pairs);

    /// <inheritdoc cref="UiToggleGroup.Value(string[])" />
    public UiToggleGroup Value(params string[] pressed) => ((UiToggleGroup)this).Value(pressed);

    /// <summary>Its <c>aria-*</c>.</summary>
    public UiToggleGroup Aria(params ReadOnlySpan<(string Name, string? Value)> pairs) => ((UiToggleGroup)this).Aria(pairs);
}
