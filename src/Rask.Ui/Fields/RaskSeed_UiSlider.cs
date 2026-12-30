#pragma warning disable CA1707, S101, IDE1006, MA0048 // the generated seeds' names, which these halves only extend
namespace Rask;

/// <summary>What <c>Ui.Slider</c> starts with.</summary>
public readonly partial struct RaskSeed_UiSlider
{
    /// <summary>Its <c>data-*</c>.</summary>
    public UiSlider Data(params ReadOnlySpan<(string Name, string? Value)> pairs) => ((UiSlider)this).Data(pairs);

    /// <inheritdoc cref="UiSlider.Value(double[])" />
    public UiSlider Value(params double[] values) => ((UiSlider)this).Value(values);

    /// <summary>Its <c>aria-*</c>.</summary>
    public UiSlider Aria(params ReadOnlySpan<(string Name, string? Value)> pairs) => ((UiSlider)this).Aria(pairs);
}
