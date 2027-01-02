namespace Rask.Site.Tests.Guides;

/// <summary>Draws its layout at once where the page stands already, and otherwise when the text has come, which the button says.</summary>
internal sealed partial class HeldPiece : Component
{
    private bool _come;

    public required string Address { get; set; }

    public bool Stands { get; set; }

    public Component? Layout { get; set; }

    protected override Component? Render() => Div[Button.OnClick(Come)["come"], Stands || _come ? Layout : null];

    private void Come()
    {
        PageTexts.KeepPieces(Address, new PagePieces(new Dictionary<string, string>(StringComparer.Ordinal) { ["0"] = "<p>come</p>" }, ""));
        _come = true;
    }
}
