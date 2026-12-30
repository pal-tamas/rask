#pragma warning disable CA1707, S101, IDE1006, MA0048 // the generated seeds' names, which these halves only extend

namespace Rask;

/// <summary>What <c>Ui.RadioGroup</c> starts with.</summary>
public readonly partial struct RaskSeed_UiRadioGroup
{
    /// <summary>Its <c>data-*</c>.</summary>
    public UiRadioGroup Data(params ReadOnlySpan<(string Name, string? Value)> pairs) => ((UiRadioGroup)this).Data(pairs);

    /// <summary>Its <c>aria-*</c>.</summary>
    public UiRadioGroup Aria(params ReadOnlySpan<(string Name, string? Value)> pairs) => ((UiRadioGroup)this).Aria(pairs);
}
