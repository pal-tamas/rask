using Rask.Core.Diagnostics;
using Rask.Core.Globalization;

namespace Rask.Core.Messaging;

// A handler outside a form — a click, a change — that threw, with no boundary of the app's own around it:
// one error toast, and the page stays as the handler left it. The toast carries the reference the log line
// does, as the error page would have; a form's save has its own sentence (SaveFault).
internal static class HandlerFault
{
    /// <summary>The sentence of a handler that failed, in English.</summary>
    internal const string English = "That did not work. Please try again.";

    /// <summary>Says that the handler failed, in an error toast, and whether a session drawing toasts took it.</summary>
    // Asked first: the reference is logged as it is made, and a fault no toast takes is the boundary's to log.
    internal static bool Say(Exception thrown)
    {
        if (!Toast.IsDrawn)
        {
            return false;
        }

        // The reference is logged as it is made: a fault the reader was told of in words of the app's own is in the log all the same.
        var sentence = $"{RaskStrings.Get(RaskString.HandlerFailed, English)} {ErrorReference.Sentence(thrown, Reached)}";
        return thrown.Data.Contains(Said) || Toast.TryError(FaultSentence.Of(sentence, thrown));
    }

    /// <summary>The reader was told of <paramref name="thrown" /> already (<c>Toast.Promise</c>): it is logged, and no toast more is shown.</summary>
    internal static void IsSaid(Exception thrown) => thrown.Data[Said] = true;

    private const string Said = "Rask.Said";

    private const string Reached = "a toast from an event handler";
}
