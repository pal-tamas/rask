namespace Rask;

/// <summary>shadcn's <c>InputGroupButton</c>: a small button inside a group. Ghost and <c>xs</c> unless a step says otherwise.</summary>
public sealed partial class UiInputGroupButton : UiBlock
{
    /// <summary>How it is drawn; as a ghost when unset, and <c>.Default</c> is the filled button.</summary>
    public Ui.InputGroupButtonVariant? Variant { get; set; }

    /// <summary>How large it is.</summary>
    public Ui.InputGroupButtonSize? Size { get; set; }

    /// <summary>What pressing it does to the form it is in.</summary>
    public Ui.ButtonType? Type { get; set; }

    /// <summary>Whether it is disabled.</summary>
    public bool? Disabled { get; set; }

    /// <summary>What the browser shows beside the pointer over it.</summary>
    public string? Title { get; set; }

    /// <summary>Runs when it is pressed.</summary>
    public Callback OnClick { get; set; }

    /// <inheritdoc />
    protected override Component? Render() => Plain();

    /// <summary>The button it is, for a part that opens something with it.</summary>
    internal UiButton Plain()
    {
        var (size, look) = Size switch
        {
            Ui.InputGroupButtonSize.Sm => ("sm", UiLook.InputGroupButtonSizeSm),
            Ui.InputGroupButtonSize.IconXs => ("icon-xs", UiLook.InputGroupButtonSizeIconXs),
            Ui.InputGroupButtonSize.IconSm => ("icon-sm", UiLook.InputGroupButtonSizeIconSm),
            _ => ("xs", UiLook.InputGroupButtonSizeXs),
        };
        Ui.ButtonVariant? variant = Variant switch
        {
            Ui.InputGroupButtonVariant.Default => null,
            Ui.InputGroupButtonVariant.Outline => Ui.ButtonVariant.Outline,
            Ui.InputGroupButtonVariant.Secondary => Ui.ButtonVariant.Secondary,
            Ui.InputGroupButtonVariant.Destructive => Ui.ButtonVariant.Destructive,
            Ui.InputGroupButtonVariant.Link => Ui.ButtonVariant.Link,
            _ => Ui.ButtonVariant.Ghost,
        };
        var button = Ui.Button.Variant(variant).Type(Type).Disabled(Disabled).Id(Id).Class(Class).Style(Style).Title(Title)
            .Drawn("button", UiLook.InputGroupButton + " " + look).Aria(Aria).Data(Pairs.With(Data, ("size", size)));
        return (UiButton)(OnClick.HasValue ? button.OnClick(() => OnClick.Invoke().AsTask()) : button)[Children ?? []];
    }
}
