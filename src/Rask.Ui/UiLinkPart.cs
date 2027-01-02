using Rask.Core.Live;

namespace Rask;

/// <summary>A part that is a link once it is given an address, and looks the same.</summary>
public abstract partial class UiLinkPart : UiPart
{
    /// <summary>Where it goes: a page of the app, or any address. It is then an <c>&lt;a&gt;</c>.</summary>
    public RouteUrl? Href { get; set; }

    /// <summary>Where it opens: <c>_blank</c> for a new tab, which then learns nothing of the page it came from.</summary>
    public string? Target { get; set; }

    /// <summary>The element it is without an address.</summary>
    private protected abstract string PlainTag { get; }

    /// <summary>Where it goes, when it goes anywhere. Not called <c>Link</c>: a member of that name would hide a button's step of it.</summary>
    private protected RouteUrl? Goal => Href is { Path: not null } ? Href : null;

    /// <inheritdoc />
    protected override string? TagName => Goal is null ? PlainTag : "a";

    /// <inheritdoc />
    protected override void WriteAttributes(StringBuilder sb)
    {
        base.WriteAttributes(sb);
        if (Goal is not { } href)
        {
            return;
        }

        var inApp = href.PageType is not null;
        AppendUrlAttr(sb, "href", inApp ? LiveOptions.PathBase + href.ToString() : href.ToString());
        if (Target is not null)
        {
            AppendAttr(sb, "target", Target);
            if (Target is "_blank")
            {
                AppendAttr(sb, "rel", "noopener noreferrer");
            }
        }
        else if (inApp)
        {
            AppendAttr(sb, "data-rask-nav", null);
        }
    }
}
