namespace Rask;

/// <summary>Base UI's <c>Select</c>: what its parts do, with no look.</summary>
public static partial class SelectPrimitive
{
    /// <summary>What <c>SelectPrimitive.Value</c> takes.</summary>
    public abstract partial class ValueProps : ComponentProps
    {
        /// <summary>Shown while nothing is chosen.</summary>
        public string? Placeholder { get; set; }
    }

    /// <summary>What <c>SelectPrimitive.Item</c> takes. A part made of it is a row of the list.</summary>
    public abstract partial class ItemProps : ComponentProps, IPickItem
    {
        /// <summary>What the member holds once this is chosen; the words written inside when unset.</summary>
        public object? Value { get; set; }

        /// <summary>Whether choosing it chooses nothing.</summary>
        public bool? None { get; set; }

        /// <summary>The words it is found and named by, when it draws more than words.</summary>
        public string? Text { get; set; }

        /// <summary>Whether it is shown and can't be chosen.</summary>
        public bool? Disabled { get; set; }

        IEnumerable<Component?>? IPickItem.Written => Children;

        /// <inheritdoc />
        protected override bool BypassRenderCache => true;
    }
}

/// <summary>Whether the row around it is chosen.</summary>
internal sealed record SelectItemScope(bool Picked);

/// <summary>Rows that belong together.</summary>
[RaskChainGroup(typeof(SelectPrimitive), "Group")]
public sealed partial class SelectGroupPrimitive : Element
{
    /// <inheritdoc />
    protected override string? TagName => "div";

    /// <inheritdoc />
    protected override void WriteAttributes(StringBuilder sb)
    {
        base.WriteAttributes(sb);
        AppendAttr(sb, "role", "group");
    }
}

/// <summary>The line between two groups.</summary>
[RaskChainGroup(typeof(SelectPrimitive), "Separator")]
public sealed partial class SelectSeparatorPrimitive : Element
{
    /// <inheritdoc />
    protected override string? TagName => "div";

    /// <inheritdoc />
    protected override void WriteAttributes(StringBuilder sb)
    {
        base.WriteAttributes(sb);
        AppendAttr(sb, "role", "separator");
    }
}

/// <summary>The words over a group.</summary>
[RaskChainGroup(typeof(SelectPrimitive), "GroupLabel")]
public sealed partial class SelectGroupLabelPrimitive : Element
{
    /// <inheritdoc />
    protected override string? TagName => "div";
}

/// <summary>The words of what is chosen, or what is written in it.</summary>
[RaskChainGroup(typeof(SelectPrimitive), "Value")]
public sealed partial class SelectValuePrimitive : ComponentProps
{
    private SelectPrimitive.ValueProps? _said;

    /// <inheritdoc />
    protected override void TakeSaid(Element said)
    {
        base.TakeSaid(said);
        _said = said as SelectPrimitive.ValueProps;
    }

    /// <inheritdoc />
    protected override Component? Render()
    {
        var (picker, view, _) = PickerScope.Of("SelectValue");
        var words = view.Says ?? _said?.Placeholder ?? picker.Waits ?? "";
        Component?[] written = [.. Children];
        // Marked, so the browser can say a pick in it before the page has.
        var span = written.Length == 0 && !picker.Ask.Many ? Span.Data("rask-list-words", words) : Span;
        return span.With(this)[written.Length == 0 ? [words] : written];
    }
}

/// <summary>The button that shows what is chosen and opens the list.</summary>
[RaskChainGroup(typeof(SelectPrimitive), "Trigger")]
public sealed partial class SelectTriggerPrimitive : ComponentProps
{
    /// <inheritdoc />
    protected override Component? Render() => UiSelectTrigger.Trigger(Button.Role("combobox")).With(this)[Children];
}

/// <summary>Where the list stands.</summary>
[RaskChainGroup(typeof(SelectPrimitive), "Portal")]
public sealed partial class SelectPortalPrimitive : Component
{
    /// <inheritdoc />
    protected override Component? Render() => PopupScope.Aside(Fragment[Children ?? []]);
}

/// <summary>What is said of where the list hangs, for the popup in it.</summary>
internal sealed record SelectPlace(Ui.Side Side, int SideOffset, Ui.Align Align, int AlignOffset, bool AlignItemWithTrigger);

/// <summary>Where the list hangs from its trigger.</summary>
[RaskChainGroup(typeof(SelectPrimitive), "Positioner")]
public sealed partial class SelectPositionerPrimitive : Component
{
    /// <summary>The side of the trigger it opens on.</summary>
    public Ui.Side Side { get; set; } = Ui.Side.Bottom;

    /// <summary>How many pixels it keeps from the trigger.</summary>
    public int SideOffset { get; set; }

    /// <summary>Which edge of the trigger it lines up with.</summary>
    public Ui.Align Align { get; set; } = Ui.Align.Center;

    /// <summary>How many pixels it is moved along the trigger.</summary>
    public int AlignOffset { get; set; }

    /// <summary>Whether the chosen row opens over the trigger.</summary>
    public bool AlignItemWithTrigger { get; set; } = true;

    /// <inheritdoc />
    protected override Component? Render() => Context.Provide(new SelectPlace(Side, SideOffset, Align, AlignOffset, AlignItemWithTrigger))[Children ?? []];
}

/// <summary>The box the list is in, which the browser opens and shuts.</summary>
[RaskChainGroup(typeof(SelectPrimitive), "Popup")]
public sealed partial class SelectPopupPrimitive : ComponentProps
{
    /// <inheritdoc />
    protected override Component? Render()
    {
        var at = Context.Get<SelectPlace>() ?? new(Ui.Side.Bottom, 0, Ui.Align.Center, 0, true);
        var popup = UiPickContent.Popup(Div, at.Side, at.Align, at.SideOffset, at.AlignOffset, at.AlignItemWithTrigger);
        return popup.With(this).Class(Class)[Children];
    }
}

/// <summary>The list. With nothing written in it, it draws the rows it was handed.</summary>
[RaskChainGroup(typeof(SelectPrimitive), "List")]
public sealed partial class SelectListPrimitive : ComponentProps
{
    /// <inheritdoc />
    protected override Component? Render()
    {
        var (picker, view, _) = PickerScope.Of("SelectContent");
        Component?[] written = [.. Children];
        return UiPickContent.List(Div.Role("listbox")).With(this)[written.Length == 0 ? [Ui.SelectGroup[picker.Rows(view)]] : written];
    }
}

/// <summary>One row.</summary>
[RaskChainGroup(typeof(SelectPrimitive), "Item")]
public sealed partial class SelectItemPrimitive : ComponentProps
{
    private SelectPrimitive.ItemProps? _said;

    /// <inheritdoc />
    protected override bool BypassRenderCache => true;

    /// <inheritdoc />
    protected override void TakeSaid(Element said)
    {
        base.TakeSaid(said);
        _said = said as SelectPrimitive.ItemProps;
    }

    /// <inheritdoc />
    protected override Component? Render()
    {
        var (picker, view, _) = PickerScope.Of("SelectItem");
        var (at, row) = view.Rows.Index().FirstOrDefault(row => ReferenceEquals(row.Item.Written, _said));
        if (row is null)
        {
            throw new InvalidOperationException("Ui.SelectItem is drawn by a component of its own, where its list can't see it: write it straight in the list.");
        }

        return Context.Provide(new SelectItemScope(view.IsPicked(row)))[picker.Item(Div.Role("option"), view, at, row).With(this)[Children]];
    }
}

/// <summary>Drawn while the row around it is chosen.</summary>
[RaskChainGroup(typeof(SelectPrimitive), "ItemIndicator")]
public sealed partial class SelectItemIndicatorPrimitive : ComponentProps
{
    /// <inheritdoc />
    protected override bool BypassRenderCache => true;

    /// <inheritdoc />
    protected override Component? Render() => Context.Get<SelectItemScope>() is { Picked: true } ? Span.AriaHidden(true).With(this)[Children] : null;
}
