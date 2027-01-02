using Rask.Core.Globalization;
using Rask.Core.Live;

namespace Rask.Core.Messaging;

/// <summary>
///     Says, in a toast, that what the person acted on changed meanwhile: a press from an older page whose item is gone or
///     was replaced (nothing ran), or a write refused over what the page showed, with a reload for what the reader loaded
///     by hand.
/// </summary>
/// <remarks>
///     For a refused write the page has read its queries again already (<see cref="ShownVersions" />): their rows are
///     current, and a form over one keeps the reader's input. What a component loaded by hand into its own fields is never
///     written over; the toast's Reload runs that component's loads again, on the reader's word. With nothing loaded by
///     hand there is nothing to reload, and the refusal is said as any other.
/// </remarks>
internal static class ChangedMeanwhile
{
    /// <summary>The sentence of a write refused against what the page or the form showed, in English.</summary>
    internal const string RereadEnglish = "Someone changed this meanwhile. We reloaded it — review it and try again.";

    /// <summary>The sentence of a change whose row somebody deleted, in English.</summary>
    internal const string DeletedEnglish = "Someone deleted this meanwhile.";

    private const string English = "This changed meanwhile.";

    /// <summary>
    ///     The refusal of a write over what the page showed, once the page has read it again. The step's own refusal on the
    ///     fresh aggregate says more than "changed meanwhile", and stays.
    /// </summary>
    internal static Stale Reread(Stale stale) =>
        stale.InnerException is Stale
            ? new Stale(stale.Sentence, stale.Failures, stale) { Reread = true }
            : new Stale(RaskStrings.Get(RaskString.ChangedMeanwhileReread, RereadEnglish), innerException: stale) { Reread = true };

    /// <summary>The refusal of a change whose row somebody deleted, once the page has read it again.</summary>
    internal static RowMissing Deleted(object? key, Exception cause) =>
        new(RaskStrings.Get(RaskString.DeletedMeanwhile, DeletedEnglish), cause) { Reread = true, Key = key };

    /// <summary>
    ///     Says a press arrived for something gone or replaced, so nothing ran — Rask's own sentence
    ///     (<see cref="RaskString.HandlerChangedMeanwhile" />), in Hungarian from Core itself.
    /// </summary>
    internal static void Say(IServiceProvider? services = null) =>
        Toast.TryShow(ToastLevel.Warning, RaskStrings.Get(RaskString.HandlerChangedMeanwhile, English), services);

    /// <summary>Says it in a toast with the reload, when <paramref name="thrown" /> is such a refusal and something loaded by hand is stale.</summary>
    /// <param name="on">The component the handler or the form belongs to, when no dispatch says whose handler runs.</param>
    /// <param name="thrown">What the handler threw.</param>
    /// <returns>Whether it was said.</returns>
    internal static bool Say(Component on, Exception thrown)
    {
        if (RereadSentence(thrown) is not { } sentence || !Toast.IsDrawn
            || ShownVersions.TakeReread(Forms.DispatchServicesScope.Dispatching?.Owner ?? on) is not { Count: > 0 } loaded)
        {
            return false;
        }

        _ = Toast.Error(sentence).Action(RaskStrings.Get(RaskString.FormReload, "Reload"), () =>
        {
            foreach (var component in loaded)
            {
                component.LoadAgain();
            }
        });
        return true;
    }

    // Of one row's write, or of several's when one of them was changed meanwhile.
    private static string? RereadSentence(Exception thrown)
    {
        if (Refusal.Of<Stale>(thrown) is { Reread: true } stale)
        {
            return stale.Sentence;
        }

        return Refusal.Of<UnprocessableContent>(thrown) is { Reread: true } rows ? rows.Sentence : null;
    }
}
