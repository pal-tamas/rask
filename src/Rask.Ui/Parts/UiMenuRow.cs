namespace Rask;

/// <summary>A row that runs something, or, with an <c>Href</c>, goes somewhere. The runtime's arrows, letters and Enter reach it.</summary>
public abstract partial class UiMenuRow : UiLinkPart
{
    /// <summary>Whether it is shown and can't be chosen.</summary>
    public bool? Disabled { get; set; }

    private protected override string PlainTag => "div";

    private protected override string? PartRole => "menuitem";

    private protected override void Say(Dictionary<string, string?> data, Dictionary<string, string?> aria)
    {
        TabIndex ??= -1;
        if (Disabled == true)
        {
            data["disabled"] = "";
            aria["disabled"] = "true";
        }
    }
}
