namespace Rask;

/// <summary>What a sidebar's own buttons share: a <c>&lt;button&gt;</c> that submits no form, and a link once it is given an address.</summary>
public abstract partial class UiSidebarPress : UiLinkPart
{
    /// <summary>Whether it is disabled, so the browser refuses the press.</summary>
    public bool? Disabled { get; set; }

    private protected abstract string PressSlot { get; }

    /// <summary>shadcn's <c>data-sidebar</c>, which classes of the parts beside it read.</summary>
    private protected abstract string Part { get; }

    private protected override string PlainTag => "button";

    private protected override string? Slot => PressSlot;

    private protected override void Say(Dictionary<string, string?> data, Dictionary<string, string?> aria)
    {
        data["sidebar"] = Part;
        if (Disabled == true && Link is not null)
        {
            aria["disabled"] = "true"; // a link has no disabled of its own
        }
    }

    /// <inheritdoc />
    protected override void WriteAttributes(StringBuilder sb)
    {
        base.WriteAttributes(sb);
        if (Link is not null || PlainTag is not "button")
        {
            return;
        }

        AppendAttr(sb, "type", "button");
        if (Disabled == true)
        {
            AppendAttr(sb, "disabled", null);
        }
    }
}
