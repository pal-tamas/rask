namespace Rask.Shadcn;

/// <summary>shadcn's <c>InputGroupButton</c>: a small button inside a group. Ghost and <c>xs</c> unless a step says otherwise.</summary>
public sealed partial class UiInputGroupButton : UiBlock
{
    /// <summary>How it is drawn.</summary>
    public Ui.ButtonVariant? Variant { get; set; }

    /// <summary>How large it is.</summary>
    public Ui.InputGroupButtonSize? Size { get; set; }

    /// <summary>What pressing it does to the form it is in.</summary>
    public Ui.ButtonType? Type { get; set; }

    /// <summary>Whether it is disabled.</summary>
    public bool? Disabled { get; set; }

    /// <summary>Runs when it is pressed.</summary>
    public Callback OnClick { get; set; }

    /// <inheritdoc />
    protected override Component? Render() => Plain();

    /// <summary>The button it is, for a part that opens something with it.</summary>
    internal UiButton Plain()
    {
        var (size, look) = Size switch
        {
            Ui.InputGroupButtonSize.Sm => ("sm", Look.InputGroupButtonSizeSm),
            Ui.InputGroupButtonSize.IconXs => ("icon-xs", Look.InputGroupButtonSizeIconXs),
            Ui.InputGroupButtonSize.IconSm => ("icon-sm", Look.InputGroupButtonSizeIconSm),
            _ => ("xs", Look.InputGroupButtonSizeXs),
        };
        var button = Ui.Button.Variant(Variant ?? Ui.ButtonVariant.Ghost).Type(Type).Disabled(Disabled).Id(Id).Class(Class).Style(Style)
            .Drawn("button", Look.InputGroupButton + " " + look).Aria(Aria).Data(Pairs.With(Data, ("size", size)));
        return (UiButton)(OnClick.HasValue ? button.OnClick(() => OnClick.Invoke().AsTask()) : button)[Children ?? []];
    }
}
