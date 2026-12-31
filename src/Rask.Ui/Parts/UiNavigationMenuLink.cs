namespace Rask;

public sealed partial class UiNavigationMenuLink : UiLinkPart
{
    /// <summary>Whether it leads to the page that is shown.</summary>
    public bool? Active { get; set; }

    private protected override string PlainTag => "a";

    private protected override void Say(Dictionary<string, string?> data, Dictionary<string, string?> aria)
    {
        if (Active == true)
        {
            data["active"] = "";
            aria["current"] = "page";
        }
    }
}
