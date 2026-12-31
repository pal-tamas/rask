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

    /// <summary>Runs as the reader opens and shuts it. With a trigger inside and <see cref="Open" />, this is how the page knows it is open.</summary>
    /// <example><code>Ui.Dialog.Open(Shown).OnOpenChange(open =&gt; Shown = open)[…]</code></example>
    public Callback<bool> OnOpenChange { get; set; }

    /// <summary>Its id; one of its own when unset.</summary>
    public string? Id { get; set; }

    /// <summary>How the reader may dismiss it: <c>any</c>, or <c>escape</c> for a question.</summary>
    private protected virtual string Dismissed => "any";

    private protected virtual string? ModalRole => null;

    /// <summary>Whether the page behind it waits until it is closed.</summary>
    private protected virtual bool IsModal => true;

    /// <summary>What the runtime is told of it, beside what is the same for all.</summary>
    private protected virtual (string, string?)[] Marks => [];

    /// <summary>What stands in it unseen.</summary>
    private protected virtual Component? Beside => null;

    private protected abstract bool IsContent(Component? child);

    private protected abstract Component Content(IEnumerable<Component?> children);

    // A title or a description written anywhere in what the page wrote: a name nothing carries is no name.
    private static bool Holds(IEnumerable<Component?> parts, Func<Component, bool> wanted) =>
        parts.Any(part => part is not null && (wanted(part) || (part is not UiModal && Holds(part.Children ?? [], wanted))));

    /// <inheritdoc />
    protected override Component? Render()
    {
        var scope = new ModalScope(Id ?? (_own ??= "ui-modal-" + InstanceNumbers.Next().ToString(CultureInfo.InvariantCulture))) { IsNested = ModalScope.Here is not null, IsModal = IsModal };
        Component?[] children = [.. Children ?? []];
        var trigger = children.FirstOrDefault(static c => c is UiOverlayTrigger or DialogPrimitive.TriggerProps);
        Component?[] rest = [.. children.Where(child => !ReferenceEquals(child, trigger))];
        (trigger as UiOverlayTrigger)?.Opens(scope.Opens);
        trigger = trigger is DialogPrimitive.TriggerProps ? Context.Provide(scope)[trigger] : trigger;

        // Closed and never opened by the page, it says nothing of it: the browser may open it, as it does the question before leaving.
        var open = Open ?? trigger is null;
        var told = Open == true || (trigger is null && open) || _opened;
        _opened |= open;

        Dictionary<string, string?> names = Pairs.Of(
            Pairs.When(Holds(rest, static c => c is UiSheetTitle or UiDialogTitle or UiAlertDialogTitle or UiDrawerTitle or DialogPrimitive.TitleProps), "labelledby", scope.TitleId),
            Pairs.When(Holds(rest, static c => c is UiSheetDescription or UiDialogDescription or UiAlertDialogDescription or UiDrawerDescription or DialogPrimitive.DescriptionProps), "describedby", scope.DescriptionId));
        // What is written is what is drawn: the content part, or, where none is, one around what is there.
        Component within = Context.Provide(scope)[rest.Any(IsContent) ? rest : [Content(rest)]];
        return [trigger, IsModal ? Window(scope.Id, names, told)[Beside, within] : Panel(scope.Id, names)[Beside, within]];
    }

    private HTMLDialogElement Window(string id, Dictionary<string, string?> names, bool told)
    {
        var dialog = Dialog.Id(id).Class("ui-modal").Role(ModalRole).Aria(names)
            .Data(Pairs.Of([("rask-modal", Dismissed), ("rask-lock", "scroll"), Pairs.When(told, "rask-modal-open", Open == false ? "false" : "true"), .. Marks]));
        dialog = OnOpenChange.HasValue ? dialog.OnToggle(e => OnOpenChange.Invoke(e.NewState is "open").AsTask()) : dialog;
        return OnClose.HasValue ? dialog.OnClose(OnClose) : dialog;
    }

    // The page behind stays in use: the browser's popover, over everything and in nobody's way.
    private HTMLDivElement Panel(string id, Dictionary<string, string?> names)
    {
        var panel = Markup.Div.Id(id).Class("ui-modal").Role("dialog").Popover(Marks.Any(static m => m.Item1 is "rask-drawer-stays") ? Popover.Manual : Popover.Auto).Aria(names)
            .Data(Pairs.Of([Pairs.When(Open is not null, "rask-popover-open", Open == true ? "true" : "false"), .. Marks]));
        return OnClose.HasValue || OnOpenChange.HasValue ? panel.OnToggle(async e =>
        {
            await OnOpenChange.Invoke(e.NewState is "open");
            if (e.NewState is "closed")
            {
                await OnClose.Invoke();
            }
        }) : panel;
    }
}
