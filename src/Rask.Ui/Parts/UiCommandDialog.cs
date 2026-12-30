namespace Rask;

/// <summary>shadcn's <c>CommandDialog</c>: a <c>Command</c> in a dialog, open for as long as the page says so.</summary>
public sealed partial class UiCommandDialog : Component
{
    /// <inheritdoc cref="UiModal.Open" />
    public bool? Open { get; set; }

    /// <inheritdoc cref="UiModal.OnClose" />
    public Callback OnClose { get; set; }

    /// <summary>Classes for the window.</summary>
    public string? Class { get; set; }

    private UiDialog Dialog(UiDialog dialog) => dialog.Open(Open).OnClose(OnClose);
}
