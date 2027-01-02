namespace Rask;

/// <remarks>
///     <para><b>API Reference</b></para>
///     <para>shadcn's <c>Toggle</c>: a button that stays pressed. <c>Ui.Toggle.Bind(() =&gt; r.Bold)[Lucide.Bold]</c>.</para>
///     <para><b>Usage</b></para>
///     <para>It shows pressed at once, before the page has answered. One with an icon alone needs a name: <c>.Aria(("label", "Bold"))</c>.</para>
/// </remarks>
public sealed partial class UiToggle : UiPlain
{
    private bool? _own;

    // The page says what it is and hears what it becomes: then it is the page's to keep.
    private bool IsKept => Pressed is not null && OnPressedChange.HasValue;

    /// <summary>Its colours.</summary>
    public Ui.ToggleVariant? Variant { get; set; }

    /// <summary>How tall it is.</summary>
    public Ui.ToggleSize? Size { get; set; }

    /// <summary>Whether it is pressed at first.</summary>
    public bool? Pressed { get; set; }

    /// <summary>Hears each press with what it is then. With <see cref="Pressed" /> beside it the page keeps the state: <c>Ui.Toggle.Pressed(_bold).OnPressedChange(on =&gt; _bold = on)</c>.</summary>
    public Callback<bool> OnPressedChange { get; set; }

    private protected override Component Over<T>(Expression<Func<T>> bind)
    {
        UiBoundToggle<T> over = Ui.Toggle.Bind(bind).Id(Id).Class(Class).Data(Data).Aria(Aria).Attributes(Attributes).Disabled(Disabled).Variant(Variant).Size(Size);
        return Children is null ? over : over[Children];
    }

    /// <inheritdoc />
    protected override Component? Render()
    {
        var pressed = IsPressed;
        UiDrawing.Space(Children);
        var button = TogglePrimitive.Root(Id, pressed, Disabled == true ? null : Turn);
        return Drawn(button.Attributes(Attributes).Aria(Pairs.With(Aria, ("pressed", pressed ? "true" : "false"))).Data(Pairs.With(Data, ("rask-pressed", pressed ? "true" : "false"))), Class, Variant, Size)[Children ?? []];
    }

    private bool IsPressed => (IsKept ? null : _own) ?? Pressed == true;

    // Turns what it is as it runs: a press made before the page answered the last one means the other way.
    private Task Turn()
    {
        var on = !IsPressed;
        _own = on;
        return OnPressedChange.HasValue ? OnPressedChange.Invoke(on).AsTask() : Task.CompletedTask;
    }
}
