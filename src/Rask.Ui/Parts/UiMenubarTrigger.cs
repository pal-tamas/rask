namespace Rask;

/// <summary>shadcn's <c>MenubarTrigger</c>: the word that opens a menu.</summary>
public sealed partial class UiMenubarTrigger : UiOverlayTrigger
{
    /// <summary>Classes for it.</summary>
    public string? Class { get; set; }

    /// <summary>Whether its menu can't be opened.</summary>
    public bool? Disabled { get; set; }

    private protected override string TriggerSlot => "menubar-trigger";

    private protected override Element Drawn() =>
        (HTMLButtonElement)Button.Type(Rask.Core.ButtonType.Button).Role("menuitem").Class(UiLook.MenubarTrigger, Class).Disabled(Disabled == true).Data("rask-bar-item", "")[Children ?? []];
}
