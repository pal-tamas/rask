using Rask.Core.Live;

namespace Rask;

/// <summary>Base UI's <c>Button</c>: what a button does, with no look.</summary>
public static partial class ButtonPrimitive
{
    /// <summary>What a button takes: what any element does, and what pressing it does.</summary>
    public abstract partial class Props : ComponentProps, IPressable
    {
        private bool _pressed;

        /// <summary>What pressing it does to the form it is in. Nothing when unset.</summary>
        public Ui.ButtonType? Type { get; set; }

        /// <summary>Whether it can't be pressed.</summary>
        public bool? Disabled { get; set; }

        /// <summary>Where it goes: a page of the app, or any address. It is then a link.</summary>
        public RouteUrl? Href { get; set; }

        /// <summary>Where it opens: <c>_blank</c> for a new tab.</summary>
        public string? Target { get; set; }

        void IPressable.IsPressed() => _pressed = true;

        internal bool Pressed => _pressed;
    }
}

/// <summary>A button, or a link where it goes somewhere.</summary>
[RaskChainGroup(typeof(ButtonPrimitive), "Root")]
public sealed partial class ButtonRootPrimitive : Element, IFormControlElement
{
    string IFormControlElement.Control => "Ui.Button";

    bool IFormControlElement.DrawnDisabled => Goal is null && DrawnDisabled.Is(_said?.Disabled, this);

    string? IFormControlElement.PostsUnder => Id;

    private ButtonPrimitive.Props? _said;

    private RouteUrl? Goal => _said?.Href is { Path: not null } href ? href : null;

    /// <inheritdoc />
    protected override string? TagName => Goal is null ? "button" : "a";

    /// <inheritdoc />
    protected override void TakeSaid(Element said)
    {
        base.TakeSaid(said);
        _said = said as ButtonPrimitive.Props;
        // A button of an icon alone has no words beside it: two things in it are an icon and words.
        UiDrawing.Space(said.Children);
    }

    /// <inheritdoc />
    protected override void WriteAttributes(StringBuilder sb)
    {
        base.WriteAttributes(sb);
        if (Goal is { } href)
        {
            var inApp = href.PageType is not null;
            AppendUrlAttr(sb, "href", inApp ? LiveOptions.PathBase + href.ToString() : href.ToString());
            if (_said!.Target is { } target)
            {
                AppendAttr(sb, "target", target);
                if (target is "_blank")
                {
                    AppendAttr(sb, "rel", "noopener noreferrer");
                }
            }
            else if (inApp)
            {
                AppendAttr(sb, "data-rask-nav", null);
            }

            return;
        }

        AppendAttr(sb, "type", _said?.Type switch { Ui.ButtonType.Submit => "submit", Ui.ButtonType.Reset => "reset", _ => "button" });
        if (_said?.Disabled == true)
        {
            AppendAttr(sb, "disabled", null);
        }
    }
}
