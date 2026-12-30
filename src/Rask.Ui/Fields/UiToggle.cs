namespace Rask;

/// <summary>shadcn's <c>Toggle</c>: a button that stays pressed. <c>Ui.Toggle.Bind(() =&gt; r.Bold)[Lucide.Bold]</c>.</summary>
/// <remarks>It shows pressed at once, before the page has answered. One with an icon alone needs a name: <c>.Aria(("label", "Bold"))</c>.</remarks>
public sealed partial class UiToggle : UiPlain
{
    private bool? _own;

    /// <summary>Its colours.</summary>
    public Ui.ToggleVariant? Variant { get; set; }

    /// <summary>How tall it is.</summary>
    public Ui.ToggleSize? Size { get; set; }

    /// <summary>Whether it is pressed at first.</summary>
    public bool? Pressed { get; set; }

    private protected override Component Over<T>(Expression<Func<T>> bind)
    {
        UiBoundToggle<T> over = Ui.Toggle.Bind(bind).Id(Id).Class(Class).Disabled(Disabled).Variant(Variant).Size(Size);
        return Children is null ? over : over[Children];
    }

    /// <inheritdoc />
    protected override Component? Render()
    {
        var pressed = _own ?? Pressed == true;
        UiDrawing.Space(Children);
        var button = ToggleLook.Button(Id, Class, Variant, Size, pressed, Disabled == true ? null : () => { _own = !pressed; return Task.CompletedTask; });
        return button.Aria(Pairs.With(Aria, ("pressed", pressed ? "true" : "false"))).Data(Pairs.With(Data, [.. button.Data!.Select(static d => (d.Key, d.Value))]))[Children ?? []];
    }
}
