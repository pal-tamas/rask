using Rask.Core.Live;

namespace Rask.Shadcn;

public static partial class Ui
{
    /// <summary>What pressing a button does. Unset, nothing of its own.</summary>
    public enum ButtonType
    {
        /// <summary>Submits the form it is in.</summary>
        Submit,
        /// <summary>Puts the form's fields back.</summary>
        Reset,
    }
}

public sealed partial class UiButton : IFormControlElement
{
    /// <summary>Where it goes: it is then an <c>&lt;a&gt;</c>, a link that looks like a button.</summary>
    public RouteUrl? Href { get; set; }

    /// <summary>What pressing it does to the form it is in.</summary>
    public Ui.ButtonType? Type { get; set; }

    /// <summary>Whether it is disabled, so the browser refuses the press.</summary>
    public bool? Disabled { get; set; }

    /// <summary>The slot of a part that is this button: <c>alert-dialog-action</c>.</summary>
    internal string? As { get; set; }

    /// <summary>The class of a part that is this button, over the button's own.</summary>
    internal string? Over { get; set; }

    /// <summary>What it asks of the dialog, the menu or the popover it is written for.</summary>
    internal (string Name, string? Value)[]? Asks { get; set; }

    private RouteUrl? Link => Href is { Path: not null } ? Href : null;

    private string Tag => Link is null ? "button" : "a";

    string IFormControlElement.Control => "Ui.Button";

    bool IFormControlElement.DrawnDisabled => Link is null && DrawnDisabled.Is(Disabled, this);

    string? IFormControlElement.PostsUnder => Id;

    /// <inheritdoc />
    protected override string? ResolveClass() => string.Join(' ', new[] { Look, Over, Class }.Where(static c => c is not null));

    private protected override void Say(Dictionary<string, string?> data, Dictionary<string, string?> aria)
    {
        if (As is not null)
        {
            data["slot"] = As;
        }

        // The icon spaces the words by where it stands: shadcn writes data-icon by hand.
        Component?[] children = [.. Children ?? []];
        if (children.Length > 1)
        {
            if (children[0] is LucideIcon first)
            {
                first.Side = "inline-start";
            }

            if (children[^1] is LucideIcon last)
            {
                last.Side = "inline-end";
            }
        }
    }

    /// <inheritdoc />
    protected override void WriteAttributes(StringBuilder sb)
    {
        base.WriteAttributes(sb);
        if (Link is { } href)
        {
            var inApp = href.PageType is not null;
            AppendUrlAttr(sb, "href", inApp ? LiveOptions.PathBase + href.ToString() : href.ToString());
            if (inApp)
            {
                AppendAttr(sb, "data-rask-nav", null);
            }
        }
        else
        {
            AppendAttr(sb, "type", Type switch { Ui.ButtonType.Submit => "submit", Ui.ButtonType.Reset => "reset", _ => "button" });
            if (Disabled == true)
            {
                AppendAttr(sb, "disabled", null);
            }
        }

        foreach (var (name, value) in Asks ?? [])
        {
            AppendAttr(sb, name, value);
        }
    }

    /// <summary>The kit's own step: what the part around it needs of the press.</summary>
    internal UiButton Asking(params (string Name, string? Value)[] asks)
    {
        Asks = [.. Asks ?? [], .. asks.Where(a => Asks?.Any(b => b.Name == a.Name) != true)];
        return this;
    }

    internal UiButton Drawn(string slot, string? over)
    {
        (As, Over) = (slot, over);
        return this;
    }
}
