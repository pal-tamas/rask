namespace Rask;

/// <summary>shadcn's <c>MenubarTrigger</c>: the word that opens a menu.</summary>
public sealed partial class UiMenubarTrigger : UiOverlayTrigger
{
    /// <summary>Whether its menu can't be opened.</summary>
    public bool? Disabled { get; set; }

    private protected override Element Trigger(Element opener, string slot, string? look = null)
    {
        opener = opener.Role("menuitem").Data(Pairs.With(opener.Data, ("rask-bar-item", "")));
        return base.Trigger(Kit.Off(opener, Disabled == true), slot, look);
    }
}
