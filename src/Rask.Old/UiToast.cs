using Rask.Core.Components;

namespace Rask.Old;

/// <summary>
///     Flux's <c>flux:toast</c>: where the app's toasts appear. Put one in the layout and every
///     <c>Toast.Success("Saved")</c> shows in it.
/// </summary>
/// <remarks>
///     <code>
///     Ui.Toast                                      // bottom end, one at a time
///     Ui.Toast.TopEnd.Invert()                      // another corner, dark on a light page
///     Ui.ToastGroup[Ui.Toast]                       // a stack
///     Ui.Toast.Persist()                            // kept across navigations: Flux's @persist('toast')
///     </code>
///     <para>
///     A toast is raised, not placed: <c>Toast.Success("Saved")</c>, <c>Toast.Error("…").Heading("…")</c>,
///     from any handler. An app that places none gets the host's own — this, in the bottom end corner, moved
///     with <c>c.Toasts</c> — and placing one here replaces it.
///     </para>
///     <para>
///     As Flux's: without a <see cref="UiToastGroup" /> a new toast takes the place of the one showing; inside one
///     they stack, as many as are raised. Each goes after its duration (five seconds unless it says otherwise;
///     <c>.For(TimeSpan.Zero)</c> keeps it), counted in the browser so it waits while the pointer is over it, and by
///     its close button — or Escape, for a toast on its own.
///     </para>
///     <para>
///     A navigation takes the toasts showing away, as <c>wire:navigate</c> takes Flux's; a toast the navigating
///     handler raised still shows on the new page. <see cref="Persist" /> keeps them.
///     </para>
/// </remarks>
public sealed partial class UiToast : Component
{
    /// <summary>Flux's default: a toast shows for five seconds unless it says otherwise.</summary>
    internal static readonly TimeSpan DefaultDuration = new ToastOptions().Duration;

    /// <summary>Which corner toasts appear in. The bottom end when unset; a group around it decides instead.</summary>
    public Ui.ToastPosition? Position { get; set; }

    /// <summary>Dark in light mode and light in dark, for every toast.</summary>
    public bool? Invert { get; set; }

    /// <summary>
    ///     Keeps the toasts showing across the app's navigations, as Flux's <c>@persist('toast')</c> around
    ///     <c>flux:toast</c> does. Off unless asked: a navigation takes them away.
    /// </summary>
    public bool? Persist { get; set; }

    /// <summary>
    ///     Classes for the call site, added to each toast's own — <c>pt-24</c> to clear a nav bar at the top.
    /// </summary>
    public string? Class { get; set; }

    /// <inheritdoc />
    protected override Component? Render()
    {
        var stack = Context.Get<UiToastStack>();
        var look = new UiToastLook(
            stack?.Position ?? Position ?? Ui.ToastPosition.BottomEnd, Invert == true, Class, DefaultDuration, stack);

        var outlet = ToastOutlet.Template((messages, dismiss) => Draw(messages, dismiss, look));
        // Each toast carries its own countdown for the browser to run, where it can wait for the pointer.
        outlet.TemplateTimes = true;
        // The host stays on the page with no toast in it: see Draw.
        outlet.TemplateKeepsItsPlace = true;
        outlet.KeepsAcrossNavigation = Persist == true;
        return outlet;
    }
}
