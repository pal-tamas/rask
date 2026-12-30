namespace Rask.Shadcn;

/// <summary>A row of a menu that is ticked: the menu stays open as it is chosen.</summary>
public abstract partial class UiMenuChoice : UiMenuRow
{
    private protected abstract bool IsChecked { get; }

    private protected abstract string Indicator { get; }

    /// <summary>What pressing it does.</summary>
    private protected abstract Func<Task> Chosen { get; }

    private protected override void Say(Dictionary<string, string?> data, Dictionary<string, string?> aria)
    {
        base.Say(data, aria);
        aria["checked"] = IsChecked ? "true" : "false";
        data[IsChecked ? "checked" : "unchecked"] = "";
        data["rask-keep-open"] = "";
        if (Disabled != true && !OnClick.HasValue)
        {
            var chosen = Chosen;
            OnClick = new Callback<PointerEvent>(_ => chosen());
        }
    }

    /// <inheritdoc />
    internal override Component?[]? ChildrenArray => null; // what is written is not all it draws

    /// <inheritdoc />
    protected override IEnumerable<Component?> RenderChildren() =>
    [
        Span.Class(Shadcn.Look.DropdownMenuItemIndicator).Data("slot", Indicator)[IsChecked ? Lucide.Check : null],
        .. base.RenderChildren(),
    ];
}
