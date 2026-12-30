#pragma warning disable CA1707, S101, IDE1006, MA0048 // the generated seeds' names, which these halves only extend

namespace Rask;

/// <summary>What <c>Ui.SidebarInput</c> starts with.</summary>
public readonly partial struct RaskSeed_UiSidebarInput
{
    /// <summary>Its <c>data-*</c>.</summary>
    public UiSidebarInput Data(params ReadOnlySpan<(string Name, string? Value)> pairs) => ((UiSidebarInput)this).Data(pairs);

    /// <summary>Its <c>aria-*</c>.</summary>
    public UiSidebarInput Aria(params ReadOnlySpan<(string Name, string? Value)> pairs) => ((UiSidebarInput)this).Aria(pairs);
}
