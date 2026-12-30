namespace Rask;

/// <summary>What a sheet, a dialog and an alert dialog share: the browser's own <c>&lt;dialog&gt;</c>, shown modal by the runtime.</summary>
/// <remarks>With a trigger inside, the browser opens it. Without one it is open as long as it is drawn, or as <see cref="Open" /> says.</remarks>
public abstract partial class UiModal : Component
{
    private string? _own;
    private bool _opened;

    /// <summary>Whether it is open, where the page decides it.</summary>
    public bool? Open { get; set; }

    /// <summary>Runs when it has closed: Escape, the cross, a press outside, a <c>Close</c> part.</summary>
    public Callback OnClose { get; set; }

    /// <summary>Its id; one of its own when unset.</summary>
    public string? Id { get; set; }

    /// <summary>How the reader may dismiss it: <c>any</c>, or <c>escape</c> for a question.</summary>
    private protected virtual string Dismissed => "any";

    private protected virtual string? ModalRole => null;

    private protected abstract bool IsContent(Component? child);

    private protected abstract Component Content(IEnumerable<Component?> children);

    // A title or a description written anywhere in what the page wrote: a name nothing carries is no name.
    private static bool Holds(IEnumerable<Component?> parts, Func<Component, bool> wanted) =>
        parts.Any(part => part is not null && (wanted(part) || (part is UiPart or UiModalContent && Holds(part.Children ?? [], wanted))));

    /// <inheritdoc />
    protected override Component? Render()
    {
        var scope = new ModalScope(Id ?? (_own ??= "ui-modal-" + InstanceNumbers.Next().ToString(CultureInfo.InvariantCulture)));
        Component?[] children = [.. Children ?? []];
        var trigger = children.OfType<UiOverlayTrigger>().FirstOrDefault();
        Component?[] rest = [.. children.Where(child => !ReferenceEquals(child, trigger))];
        trigger?.Opens(("command", "show-modal"), ("commandfor", scope.Id), ("aria-haspopup", "dialog"));

        // Closed and never opened by the page, it says nothing of it: the browser may open it, as it does the question before leaving.
        var open = Open ?? trigger is null;
        var told = Open == true || (trigger is null && open) || _opened;
        _opened |= open;

        var dialog = Dialog.Id(scope.Id).Class("ui-modal").Role(ModalRole)
            .Aria(Pairs.Of(
                Pairs.When(Holds(rest, static c => c is UiSheetTitle or UiDialogTitle or UiAlertDialogTitle), "labelledby", scope.TitleId),
                Pairs.When(Holds(rest, static c => c is UiSheetDescription or UiDialogDescription or UiAlertDialogDescription), "describedby", scope.DescriptionId)))
            .Data(Pairs.Of(("rask-modal", Dismissed), ("rask-lock", "scroll"), Pairs.When(told, "rask-modal-open", Open == false ? "false" : "true")));

        if (OnClose.HasValue)
        {
            dialog = dialog.OnClose(OnClose);
        }

        // What is written is what is drawn: the content part, or, where none is, one around what is there.
        return [trigger, dialog[Context.Provide(scope)[rest.Any(IsContent) ? rest : [Content(rest)]]]];
    }
}
