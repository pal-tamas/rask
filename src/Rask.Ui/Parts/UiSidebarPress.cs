namespace Rask;

/// <summary>What a sidebar's own buttons share: a <c>&lt;button&gt;</c> that submits no form, and a link once it is given an address.</summary>
public abstract partial class UiSidebarPress : UiLinkPart
{
    /// <summary>Whether it is disabled, so the browser refuses the press.</summary>
    public bool? Disabled { get; set; }

    private protected override string PlainTag => "button";

    private protected override void Say(Dictionary<string, string?> data, Dictionary<string, string?> aria)
    {
        if (Disabled == true && Goal is not null)
        {
            aria["disabled"] = "true"; // a link has no disabled of its own
        }
    }

    /// <inheritdoc />
    protected override void WriteAttributes(StringBuilder sb)
    {
        base.WriteAttributes(sb);
        if (Goal is not null || PlainTag is not "button")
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
