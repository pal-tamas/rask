namespace Rask;

/// <summary>shadcn's <c>Popover</c>. The browser opens and shuts it: its trigger, Escape and a press outside need no code.</summary>
/// <remarks>A page that shuts it itself keeps whether it is open: <c>Ui.Popover.Open(Shown).OnOpenChange(open =&gt; Shown = open)</c>.</remarks>
public sealed partial class UiPopover : UiPopup
{
    /// <summary>Whether it is open, where the page keeps it; with <see cref="OnOpenChange" />, which says when the reader opens and shuts it.</summary>
    public bool? Open { get; set; }

    /// <summary>Runs as the reader opens and shuts it.</summary>
    public Callback<bool> OnOpenChange { get; set; }

    private protected override string Kind => "dialog";

    private protected override PopupScope Scope(string id) => new(id) { Open = Open, Toggled = OnOpenChange.HasValue ? shown => OnOpenChange.Invoke(shown).AsTask() : null };
}
