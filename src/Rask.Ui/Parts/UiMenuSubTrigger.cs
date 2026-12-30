namespace Rask;

/// <summary>The row that opens a menu beside it.</summary>
public abstract partial class UiMenuSubTrigger : UiMenuRow
{
    private protected abstract string ArrowLook { get; }

    private protected override string? PartStyle => MenuSubScope.Here is { } scope ? "anchor-name:--" + scope.Anchor : null;

    private protected override void Say(Dictionary<string, string?> data, Dictionary<string, string?> aria)
    {
        base.Say(data, aria);
        aria["haspopup"] = "menu";
        data["rask-safe-area"] = "";
    }

    /// <inheritdoc />
    internal override Component?[]? ChildrenArray => null; // what is written is not all it draws

    /// <inheritdoc />
    protected override IEnumerable<Component?> RenderChildren() => [.. base.RenderChildren(), Lucide.ChevronRight.Class(ArrowLook)];
}
