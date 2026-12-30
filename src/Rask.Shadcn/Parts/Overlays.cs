namespace Rask.Shadcn;

/// <summary>What the parts inside a dialog need of it: its id, for who closes it and what names it.</summary>
internal sealed record ModalScope(string Id)
{
    internal string TitleId => Id + "-title";

    internal string DescriptionId => Id + "-description";

    internal static ModalScope? Here => Context.Get<ModalScope>();

    internal (string, string?)[] Closes => [("command", "request-close"), ("commandfor", Id)];
}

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
        var scope = new ModalScope(Id ?? (_own ??= "ui-modal-" + UiInstanceCounter.Next().ToString(CultureInfo.InvariantCulture)));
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

/// <summary>shadcn's <c>Sheet</c>: a panel that comes in from the side of the screen.</summary>
public sealed partial class UiSheet : UiModal
{
    private protected override bool IsContent(Component? child) => child is UiSheetContent;

    private protected override Component Content(IEnumerable<Component?> children) => Ui.SheetContent[children];
}

/// <summary>shadcn's <c>Dialog</c>: a window over the page.</summary>
public sealed partial class UiDialog : UiModal
{
    private protected override bool IsContent(Component? child) => child is UiDialogContent;

    private protected override Component Content(IEnumerable<Component?> children) => Ui.DialogContent[children];
}

/// <summary>shadcn's <c>AlertDialog</c>: a question that has to be answered. A press outside doesn't close it.</summary>
public sealed partial class UiAlertDialog : UiModal
{
    private protected override string Dismissed => "escape";

    private protected override string? ModalRole => "alertdialog";

    private protected override bool IsContent(Component? child) => child is UiAlertDialogContent;

    private protected override Component Content(IEnumerable<Component?> children) => Ui.AlertDialogContent[children];
}

/// <summary>The panel of an overlay with what is behind it.</summary>
public abstract partial class UiModalContent : Component
{
    /// <summary>Classes for the panel.</summary>
    public string? Class { get; set; }

    private protected Component Panel(string slot, string look, string overlay, string overlayLook, Component? cross, params (string, string?)[] marks) =>
        Markup.Fragment[
            Div.Class(look, Class).Data(Pairs.Of([("slot", slot), ("open", ""), .. marks]))[Children ?? [], cross],
            // The dimmed page: a press on it asks the dialog to close, as Escape does. Neither the keyboard nor a screen reader meets it, and
            // it stands last, so that the dialog's first field is what takes the focus.
            Button.Type(Rask.Core.ButtonType.Button).TabIndex(-1).Aria("hidden", "true").Class(overlayLook).Data(("slot", overlay), ("open", ""))
                .Attributes(slot == "alert-dialog-content" ? [] : ModalScope.Here?.Closes ?? [])
        ];

    private protected static Component Cross(string slot, string look) =>
        Ui.Button.Ghost.IconSm.Drawn(slot, look).Asking(ModalScope.Here?.Closes ?? []).Aria("label", RaskStrings.Get(RaskString.ModalClose, "Close"))[Lucide.X];
}

/// <summary>shadcn's <c>SheetContent</c>. Written only to say something of it: its side, its width.</summary>
public sealed partial class UiSheetContent : UiModalContent
{
    /// <summary>The side it comes from; the right when unset.</summary>
    public Ui.SheetContentSide? Side { get; set; }

    /// <summary>False leaves the cross out.</summary>
    public bool? ShowCloseButton { get; set; }

    /// <inheritdoc />
    protected override Component? Render() => Panel(
        "sheet-content", Look.SheetContent, "sheet-overlay", Look.SheetOverlay,
        ShowCloseButton == false ? null : Cross("sheet-close", Look.SheetClose),
        ("side", Side switch { Ui.SheetContentSide.Left => "left", Ui.SheetContentSide.Top => "top", Ui.SheetContentSide.Bottom => "bottom", _ => "right" }));
}

/// <summary>shadcn's <c>DialogContent</c>. Written only to say something of it.</summary>
public sealed partial class UiDialogContent : UiModalContent
{
    /// <summary>False leaves the cross out.</summary>
    public bool? ShowCloseButton { get; set; }

    /// <inheritdoc />
    protected override Component? Render() => Panel(
        "dialog-content", Look.DialogContent, "dialog-overlay", Look.DialogOverlay, ShowCloseButton == false ? null : Cross("dialog-close", Look.DialogClose));
}

/// <summary>shadcn's <c>AlertDialogContent</c>. Written only to say something of it.</summary>
public sealed partial class UiAlertDialogContent : UiModalContent
{
    /// <summary>How large it is.</summary>
    public Ui.AlertDialogContentSize? Size { get; set; }

    /// <inheritdoc />
    protected override Component? Render() => Panel(
        "alert-dialog-content", Look.AlertDialogContent, "alert-dialog-overlay", Look.AlertDialogOverlay, null,
        ("size", Size == Ui.AlertDialogContentSize.Sm ? "sm" : "default"));
}

public sealed partial class UiSheetTitle { private protected override string? PartId => ModalScope.Here?.TitleId; }

public sealed partial class UiSheetDescription { private protected override string? PartId => ModalScope.Here?.DescriptionId; }

public sealed partial class UiDialogTitle { private protected override string? PartId => ModalScope.Here?.TitleId; }

public sealed partial class UiDialogDescription { private protected override string? PartId => ModalScope.Here?.DescriptionId; }

public sealed partial class UiAlertDialogTitle { private protected override string? PartId => ModalScope.Here?.TitleId; }

public sealed partial class UiAlertDialogDescription { private protected override string? PartId => ModalScope.Here?.DescriptionId; }

/// <summary>What opens an overlay: it draws the button written inside, or one around the words written inside.</summary>
public abstract partial class UiOverlayTrigger : Component
{
    private (string, string?)[] _asks = [];
    private string? _style;

    private protected abstract string TriggerSlot { get; }

    internal void Opens(params (string, string?)[] asks) => _asks = asks;

    internal void Anchors(string name) => _style = "anchor-name:--" + name;

    /// <inheritdoc />
    protected override Component? Render()
    {
        Component?[] children = [.. Children ?? []];
        var button = children is [UiButton own] ? own : (UiButton)Ui.Button.Outline[children];
        button = button.Drawn(TriggerSlot, null).Asking(_asks);
        return _style is null ? button : button.Style(_style);
    }
}

/// <summary>shadcn's <c>SheetTrigger</c>.</summary>
public sealed partial class UiSheetTrigger : UiOverlayTrigger { private protected override string TriggerSlot => "sheet-trigger"; }

/// <summary>shadcn's <c>DialogTrigger</c>.</summary>
public sealed partial class UiDialogTrigger : UiOverlayTrigger { private protected override string TriggerSlot => "dialog-trigger"; }

/// <summary>shadcn's <c>AlertDialogTrigger</c>.</summary>
public sealed partial class UiAlertDialogTrigger : UiOverlayTrigger { private protected override string TriggerSlot => "alert-dialog-trigger"; }

/// <summary>shadcn's <c>PopoverTrigger</c>.</summary>
public sealed partial class UiPopoverTrigger : UiOverlayTrigger { private protected override string TriggerSlot => "popover-trigger"; }

/// <summary>shadcn's <c>DropdownMenuTrigger</c>.</summary>
public sealed partial class UiDropdownMenuTrigger : UiOverlayTrigger { private protected override string TriggerSlot => "dropdown-menu-trigger"; }

/// <summary>What closes the dialog it stands in: the button written inside, or an outlined one around its words.</summary>
public abstract partial class UiModalClose : Component
{
    private protected abstract string CloseSlot { get; }

    /// <inheritdoc />
    protected override Component? Render()
    {
        Component?[] children = [.. Children ?? []];
        var button = children is [UiButton own] ? own : (UiButton)Ui.Button.Outline[children];
        // Pressed in a form it is the reader's answer: what was typed is let go, and nothing asks about it.
        return button.Drawn(CloseSlot, null).Asking([.. ModalScope.Here?.Closes ?? [], ("data-rask-discard", null)]);
    }
}

/// <summary>shadcn's <c>SheetClose</c>.</summary>
public sealed partial class UiSheetClose : UiModalClose { private protected override string CloseSlot => "sheet-close"; }

/// <summary>shadcn's <c>DialogClose</c>.</summary>
public sealed partial class UiDialogClose : UiModalClose { private protected override string CloseSlot => "dialog-close"; }

/// <summary>shadcn's <c>DialogFooter</c>.</summary>
public sealed partial class UiDialogFooter : UiPart
{
    /// <inheritdoc />
    protected override string? TagName => "div";

    private protected override string Slot => "dialog-footer";

    private protected override string? Look => Shadcn.Look.DialogFooter;
}

/// <summary>shadcn's <c>AlertDialogCancel</c>: no. Outlined, and it closes the question.</summary>
public sealed partial class UiAlertDialogCancel : Component
{
    /// <summary>What it adds to its button, for a question the runtime asks.</summary>
    public IReadOnlyDictionary<string, string?>? Attributes { get; set; }

    /// <inheritdoc />
    protected override Component? Render() =>
        Ui.Button.Outline.Drawn("alert-dialog-cancel", Look.AlertDialogCancel).Asking(ModalScope.Here?.Closes ?? []).Attributes(Attributes)[Children ?? []];
}

/// <summary>shadcn's <c>AlertDialogAction</c>: yes. It runs its handler and closes the question.</summary>
public sealed partial class UiAlertDialogAction : Component
{
    /// <summary>How it is drawn: <c>.Destructive</c> for what can't be undone.</summary>
    public Ui.ButtonVariant? Variant { get; set; }

    /// <summary>What yes does.</summary>
    public Callback OnClick { get; set; }

    /// <summary>What it adds to its button, for a question the runtime asks.</summary>
    public IReadOnlyDictionary<string, string?>? Attributes { get; set; }

    /// <inheritdoc />
    protected override Component? Render() =>
        Ui.Button.Variant(Variant).Drawn("alert-dialog-action", Look.AlertDialogAction).Asking(ModalScope.Here?.Closes ?? []).Attributes(Attributes)
            .OnClick(() => OnClick.Invoke().AsTask())[Children ?? []];
}
