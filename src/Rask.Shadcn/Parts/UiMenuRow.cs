namespace Rask.Shadcn;

/// <summary>What every row of a menu that can be chosen shares: the runtime's arrows, letters and Enter reach it.</summary>
public abstract partial class UiMenuRow : UiLinkPart
{
    /// <summary>Whether it is shown and can't be chosen.</summary>
    public bool? Disabled { get; set; }

    /// <summary>Whether its words are indented, in line with rows that have an icon.</summary>
    public bool? Inset { get; set; }

    private protected override string PlainTag => "div";

    private protected override string? PartRole => "menuitem";

    private protected override void Say(Dictionary<string, string?> data, Dictionary<string, string?> aria)
    {
        TabIndex ??= -1;
        if (Inset == true)
        {
            data["inset"] = "true";
        }

        if (Disabled == true)
        {
            data["disabled"] = "";
            aria["disabled"] = "true";
        }
    }
}
