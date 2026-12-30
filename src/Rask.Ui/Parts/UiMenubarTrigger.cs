namespace Rask;

/// <summary>shadcn's <c>MenubarTrigger</c>: the word that opens a menu.</summary>
public sealed partial class UiMenubarTrigger : UiOverlayTrigger
{
    /// <summary>Classes for it.</summary>
    public string? Class { get; set; }

    /// <summary>Whether its menu can't be opened.</summary>
    public bool? Disabled { get; set; }

    private protected override string TriggerSlot => "menubar-trigger";

    // Said in its own chain: what is set on an element after the chain that made it is not drawn.
    private protected override Element Drawn((string Name, string? Value)[] asks, string? style) =>
        (HTMLButtonElement)Button.Type(Rask.Core.ButtonType.Button).Role("menuitem").Class(UiLook.MenubarTrigger, Class).Style(style).Disabled(Disabled == true)
            .Data(("slot", TriggerSlot), ("rask-bar-item", "")).Attributes(asks)[Children ?? []];
}
