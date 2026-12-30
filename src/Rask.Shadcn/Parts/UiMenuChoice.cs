namespace Rask.Shadcn;

/// <summary>A row of a menu that is ticked: the menu stays open as it is chosen.</summary>
public abstract partial class UiMenuChoice : UiMenuRow
{
    private protected abstract bool IsChecked { get; }

    private protected abstract string Indicator { get; }

    private protected override void Say(Dictionary<string, string?> data, Dictionary<string, string?> aria)
    {
        base.Say(data, aria);
        aria["checked"] = IsChecked ? "true" : "false";
        data[IsChecked ? "checked" : "unchecked"] = "";
        data["rask-keep-open"] = "";
    }

    /// <inheritdoc />
    protected override IEnumerable<Component?> RenderChildren() =>
    [
        Span.Class(Shadcn.Look.DropdownMenuItemIndicator).Data("slot", Indicator)[IsChecked ? Lucide.Check : null],
        .. base.RenderChildren(),
    ];
}
