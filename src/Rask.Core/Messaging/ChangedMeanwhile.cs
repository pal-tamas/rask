using Rask.Core.Globalization;
using Rask.Core.Live;

namespace Rask.Core.Messaging;

/// <summary>
///     Says a write refused over what the page showed — someone changed it meanwhile — with a reload for what the reader
///     loaded by hand.
/// </summary>
/// <remarks>
///     The page has read its queries again already (<see cref="ShownVersions" />): their rows are current, and a form over
///     one keeps the reader's input. What a component loaded by hand into its own fields is never written over; the
///     toast's Reload runs that component's loads again, on the reader's word. With nothing loaded by hand there is
///     nothing to reload, and the refusal is said as any other.
/// </remarks>
internal static class ChangedMeanwhile
{
    /// <summary>Says it in a toast with the reload, when <paramref name="thrown" /> is such a refusal and something loaded by hand is stale.</summary>
    /// <param name="on">The component the handler or the form belongs to, when no dispatch says whose handler runs.</param>
    /// <param name="thrown">What the handler threw.</param>
    /// <returns>Whether it was said.</returns>
    internal static bool Say(Component on, Exception thrown)
    {
        if (Refusal.Of<Stale>(thrown) is not { Reread: true } stale || !Toast.IsDrawn
            || ShownVersions.TakeReread(Forms.DispatchServicesScope.Dispatching?.Owner ?? on) is not { Count: > 0 } loaded)
        {
            return false;
        }

        _ = Toast.Error(stale.Sentence).Action(RaskStrings.Get(RaskString.FormReload, "Reload"), () =>
        {
            foreach (var component in loaded)
            {
                component.LoadAgain();
            }
        });
        return true;
    }
}
