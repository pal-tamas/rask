#pragma warning disable CA1707, S101, IDE1006, MA0048 // the generated seeds' names, which these halves only extend

namespace Rask;

/// <summary>What <c>Ui.Textarea</c> starts with.</summary>
public readonly partial struct RaskSeed_UiTextarea
{
    /// <summary>Its <c>data-*</c>.</summary>
    public UiTextarea Data(params ReadOnlySpan<(string Name, string? Value)> pairs) => ((UiTextarea)this).Data(pairs);

    /// <summary>Its <c>aria-*</c>.</summary>
    public UiTextarea Aria(params ReadOnlySpan<(string Name, string? Value)> pairs) => ((UiTextarea)this).Aria(pairs);
}
