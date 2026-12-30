#pragma warning disable CA1707, S101, IDE1006, MA0048 // the generated seeds' names, which these halves only extend
namespace Rask;

/// <summary>What <c>Ui.ToggleGroup</c> starts with that no property can hold: several values written one by one.</summary>
public readonly partial struct RaskSeed_UiToggleGroup
{
    /// <inheritdoc cref="UiToggleGroup.Value(string[])" />
    public UiToggleGroup Value(params string[] pressed) => ((UiToggleGroup)this).Value(pressed);
}
