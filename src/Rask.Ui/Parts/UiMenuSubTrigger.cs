namespace Rask;

/// <summary>The row that opens a menu beside it.</summary>
public abstract partial class UiMenuSubTrigger : UiMenuRow
{
    private protected override string? PartStyle => MenuSubScope.Here is { } scope ? "anchor-name:--" + scope.Anchor : null;

    private protected override void Say(Dictionary<string, string?> data, Dictionary<string, string?> aria)
    {
        base.Say(data, aria);
        aria["haspopup"] = "menu";
        data["rask-safe-area"] = "";
    }
}
