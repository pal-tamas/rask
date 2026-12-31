namespace Rask;

/// <summary>Base UI's <c>Dialog</c>: what its parts do, with no look. A dialog's file of your own is written of them, as shadcn's is.</summary>
public static partial class DialogPrimitive
{
    /// <summary>What <c>DialogPrimitive.Trigger</c> takes. A part made of it is found as the dialog's trigger.</summary>
    public abstract partial class TriggerProps : ComponentProps;

    /// <summary>What <c>DialogPrimitive.Popup</c> takes. A part made of it is the dialog's window.</summary>
    public abstract partial class PopupProps : ComponentProps;

    /// <summary>What <c>DialogPrimitive.Title</c> takes. A part made of it names the dialog.</summary>
    public abstract partial class TitleProps : ComponentProps;

    /// <summary>What <c>DialogPrimitive.Description</c> takes. A part made of it describes the dialog.</summary>
    public abstract partial class DescriptionProps : ComponentProps;

    /// <summary>A press on the dimmed page asks the dialog to close, as Escape does. Neither the keyboard nor a screen reader meets it.</summary>
    internal static HTMLButtonElement Dimmed(HTMLButtonElement backdrop) => Closing(AlertDialogPrimitive.Backdrop(backdrop));

    internal static T Closing<T>(T button)
        where T : Element => Kit.Asking(button, ModalScope.Here?.Closes ?? []);
}

/// <summary>The element that opens the dialog: the one written inside, or a plain button around its words.</summary>
[RaskChainGroup(typeof(DialogPrimitive), "Trigger")]
public sealed partial class DialogTriggerPrimitive : ComponentProps
{
    /// <inheritdoc />
    protected override Component? Render() => Kit.Pressed(Children, this, ModalScope.Here?.Opens ?? []);
}

/// <summary>The element that closes the dialog it stands in: the one written inside, or a plain button around its words.</summary>
[RaskChainGroup(typeof(DialogPrimitive), "Close")]
public sealed partial class DialogClosePrimitive : ComponentProps
{
    /// <inheritdoc />
    protected override Component? Render() => Kit.Pressed(Children, this, [.. ModalScope.Here?.Closes ?? [], ("data-rask-discard", null)]);
}

/// <summary>Where the window and the dimmed page behind it stand. The window is drawn first, so that its first field takes the focus.</summary>
[RaskChainGroup(typeof(DialogPrimitive), "Portal")]
public sealed partial class DialogPortalPrimitive : Component
{
    /// <inheritdoc />
    protected override Component? Render() => Fragment[(Children ?? []).Reverse()];
}

/// <summary>The dimmed page: a press on it asks the dialog to close.</summary>
[RaskChainGroup(typeof(DialogPrimitive), "Backdrop")]
public sealed partial class DialogBackdropPrimitive : Element
{
    /// <inheritdoc />
    protected override string? TagName => "button";

    /// <inheritdoc />
    protected override void WriteAttributes(StringBuilder sb)
    {
        base.WriteAttributes(sb);
        AppendAttr(sb, "type", "button");
        AppendAttr(sb, "tabindex", "-1");
        AppendAttr(sb, "aria-hidden", "true");
        AppendAttr(sb, "data-open", "");
        foreach (var (name, value) in ModalScope.Here?.Closes ?? [])
        {
            AppendAttr(sb, name, value);
        }
    }
}

/// <summary>The window.</summary>
[RaskChainGroup(typeof(DialogPrimitive), "Popup")]
public sealed partial class DialogPopupPrimitive : Element
{
    /// <inheritdoc />
    protected override string? TagName => "div";

    /// <inheritdoc />
    protected override void WriteAttributes(StringBuilder sb)
    {
        base.WriteAttributes(sb);
        AppendAttr(sb, "data-open", "");
    }
}

/// <summary>The heading that names the dialog.</summary>
[RaskChainGroup(typeof(DialogPrimitive), "Title")]
public sealed partial class DialogTitlePrimitive : Element
{
    /// <inheritdoc />
    protected override string? TagName => "h2";

    /// <inheritdoc />
    protected override void WriteAttributes(StringBuilder sb)
    {
        if (Id is null && ModalScope.Here is { } scope)
        {
            AppendAttr(sb, "id", scope.TitleId);
        }

        base.WriteAttributes(sb);
    }
}

/// <summary>The words that describe the dialog.</summary>
[RaskChainGroup(typeof(DialogPrimitive), "Description")]
public sealed partial class DialogDescriptionPrimitive : Element
{
    /// <inheritdoc />
    protected override string? TagName => "p";

    /// <inheritdoc />
    protected override void WriteAttributes(StringBuilder sb)
    {
        if (Id is null && ModalScope.Here is { } scope)
        {
            AppendAttr(sb, "id", scope.DescriptionId);
        }

        base.WriteAttributes(sb);
    }
}
