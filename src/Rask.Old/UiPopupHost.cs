namespace Rask.Old;

/// <summary>
///     What a <see cref="UiDropdown" /> or a <see cref="UiContext" /> tells the panel inside it: the id it is opened
///     by, where it sits, and who to tell when the reader opens or closes it.
/// </summary>
/// <param name="PanelId">The id the trigger's <c>popovertarget</c>, or the right-click hook, names.</param>
/// <param name="Style">Where the panel sits: anchor positioning against the trigger, or the pointer's position.</param>
/// <param name="Controlled">The open state the page asked for, when the page owns it.</param>
/// <param name="Detail">A value for the panel's <c>data-detail</c>.</param>
/// <param name="Toggled">
///     Tells the host the reader opened or closed the panel. Null when the page did not ask to hear it: the
///     panel then listens for nothing, and opening and closing it is the browser's alone.
/// </param>
/// <param name="Hover">The pointer opens the panel, so the page behind it keeps its pointer and its scroll.</param>
/// <param name="Place">
///     The same place in the runtime's words, for the panel's <c>data-rask-place</c>: the side, the alignment,
///     the gap and the offset. The runtime keeps the open panel inside the viewport from it (rask-place.ts).
/// </param>
/// <param name="Marked">
///     The panel says <c>data-open</c> while it shows, in the task the browser opens it in (rask-toggle.ts): a
///     dropdown's does, beside its root and trigger, as Flux's does; a context menu's does not, nor does Flux's.
/// </param>
internal sealed record UiPopupHost(
    string PanelId,
    string Style,
    bool? Controlled,
    string? Detail,
    Func<bool, Task>? Toggled,
    bool Hover = false,
    string? Place = null,
    bool Marked = false);
