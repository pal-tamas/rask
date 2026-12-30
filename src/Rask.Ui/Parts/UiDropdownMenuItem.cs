namespace Rask;

/// <summary>shadcn's <c>DropdownMenuItem</c>: a row that runs something, or goes somewhere with <see cref="Href" />.</summary>
public sealed partial class UiDropdownMenuItem : UiPart
{
    /// <summary><c>.Destructive</c> for what can't be undone.</summary>
    public Ui.DropdownMenuItemVariant? Variant { get; set; }

    /// <summary>Where it goes.</summary>
    public RouteUrl? Href { get; set; }

    /// <summary>Whether it is shown and can't be chosen.</summary>
    public bool? Disabled { get; set; }

    /// <inheritdoc />
    protected override string? TagName => Href is { Path: not null } ? "a" : "div";

    private protected override string Slot => "dropdown-menu-item";

    private protected override string? PartRole => "menuitem";

    private protected override string? Look => UiLook.DropdownMenuItem;

    private protected override (string Name, string Value)? Mark => ("variant", Variant == Ui.DropdownMenuItemVariant.Destructive ? "destructive" : "default");

    private protected override void Say(Dictionary<string, string?> data, Dictionary<string, string?> aria)
    {
        TabIndex ??= -1;
        if (Disabled == true)
        {
            data["disabled"] = "";
            aria["disabled"] = "true";
        }
    }

    /// <inheritdoc />
    protected override void WriteAttributes(StringBuilder sb)
    {
        base.WriteAttributes(sb);
        if (Href is { Path: not null } href)
        {
            var inApp = href.PageType is not null;
            AppendUrlAttr(sb, "href", inApp ? Rask.Core.Live.LiveOptions.PathBase + href.ToString() : href.ToString());
            if (inApp)
            {
                AppendAttr(sb, "data-rask-nav", null);
            }
        }
    }
}
