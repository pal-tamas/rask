namespace Rask;

public abstract partial class UiButtonBase : IFormControlElement
{
    /// <summary>What pressing it does to the form it is in.</summary>
    public Ui.ButtonType? Type { get; set; }

    /// <summary>Whether it is disabled, so the browser refuses the press.</summary>
    public bool? Disabled { get; set; }

    /// <summary>Whether it can't be pressed.</summary>
    private protected virtual bool Off => Disabled == true;

    /// <summary>What it does to its form, for a part made of it: that one's own where the call site doesn't say.</summary>
    private protected virtual Ui.ButtonType? Does => Type;

    /// <summary>What it asks of the dialog it is written for.</summary>
    private protected virtual (string Name, string? Value)[] Asks => [];

    private bool Submits => Goal is null && Does == Ui.ButtonType.Submit;

    /// <inheritdoc />
    internal override Component?[]? ChildrenArray => Submits ? null : base.ChildrenArray; // what is written is not all it draws

    /// <inheritdoc />
    /// <remarks>
    ///     A submit button carries shadcn's spinner, not seen until the runtime marks the button as waiting for its form's save (rask-loading.ts, parts.css): that
    ///     is known in the browser alone while the save is on its way.
    /// </remarks>
    protected override IEnumerable<Component?> RenderChildren() =>
        Submits ? [Ui.Spinner.Key("rask-waits").Data("rask-waits", ""), .. base.RenderChildren()] : base.RenderChildren();

    string IFormControlElement.Control => "Ui.Button";

    bool IFormControlElement.DrawnDisabled => Goal is null && DrawnDisabled.Is(Disabled, this);

    string? IFormControlElement.PostsUnder => Id;

    private protected override void Say(Dictionary<string, string?> data, Dictionary<string, string?> aria)
    {
        // A button of an icon alone has no words beside it, only a name for a screen reader.
        if (Size is not (Ui.ButtonSize.Icon or Ui.ButtonSize.IconXs or Ui.ButtonSize.IconSm or Ui.ButtonSize.IconLg))
        {
            UiDrawing.Space(Children);
        }
    }

    /// <inheritdoc />
    protected override void WriteAttributes(StringBuilder sb)
    {
        base.WriteAttributes(sb);
        if (Goal is null)
        {
            AppendAttr(sb, "type", Does switch { Ui.ButtonType.Submit => "submit", Ui.ButtonType.Reset => "reset", _ => "button" });
            if (Off)
            {
                AppendAttr(sb, "disabled", null);
            }
        }

        foreach (var (name, value) in Asks)
        {
            AppendAttr(sb, name, value);
        }
    }
}
