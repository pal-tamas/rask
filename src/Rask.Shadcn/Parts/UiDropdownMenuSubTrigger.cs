namespace Rask.Shadcn;

/// <summary>shadcn's <c>DropdownMenuSubTrigger</c>: the row that opens a menu beside it.</summary>
public sealed partial class UiDropdownMenuSubTrigger : UiMenuRow
{
    private protected override string Slot => "dropdown-menu-sub-trigger";

    private protected override string? Look => Shadcn.Look.DropdownMenuSubTrigger;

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
    protected override IEnumerable<Component?> RenderChildren() => [.. base.RenderChildren(), Lucide.ChevronRight.Class(Shadcn.Look.DropdownMenuSubTriggerIconPlaceholder)];
}
