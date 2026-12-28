using System.ComponentModel;
using Rask.Core.Live;

namespace Rask.Core;

// A CALLBACK IS THE LATEST ONE, AT NO REDRAW.
//
// A callback never counts as a change (it is a fresh closure every render), so a component whose only changed input is
// one keeps what it drew — and what it drew held the callback of the render it was drawn in: a row menu's delete ran
// over the row as the page had read it one render, or ten, ago. So a component of its own is handed one delegate for as
// long as it is handed a callback of one shape, and each render of its parent swaps what that delegate runs
// (LatestHandler). The generated code calls the four steps of it:
//
//   entry   Unwritten   what the last render handed over waits, unwritten,
//   step    Latest      the chain hands one over: swapped in, or — the first, or of another shape — held anew,
//   key     Carried     a Key written after the step keeps another instance: what was handed over goes to it,
//   drain   Settled     the chain has ended: what it did not write is gone, and the component is drawn without it.
//
// A FUNCTION a component draws with (an Fn, a template) is another matter: what it answers is in the markup, so nothing
// short of asking it again shows the new answer. A component handed one is drawn with its parent (DrawAgain), as one
// handed children is.
public static partial class BuilderRuntime
{
    /// <summary>What <paramref name="target" /> holds for a callback as its entry opens: the last render's, unwritten until a step hands one over.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static Callback Unwritten(Component target, Callback held) => new(Waiting(target, held.Handler));

    /// <inheritdoc cref="Unwritten(Component, Callback)" />
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static Callback<T> Unwritten<T>(Component target, Callback<T> held) => new(Waiting(target, held.Handler));

    /// <inheritdoc cref="Unwritten(Component, Callback)" />
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static Callback<T1, T2> Unwritten<T1, T2>(Component target, Callback<T1, T2> held) => new(Waiting(target, held.Handler));

    /// <summary>What <paramref name="target" /> holds once a step hands it <paramref name="handed" />: one delegate, running the latest.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static Callback Latest(Component target, Callback held, Callback handed) =>
        new(Holds(target, held.Handler, handed.Handler, out var now) ? now : LatestHandler.Over(target, handed.Handler!));

    /// <inheritdoc cref="Latest(Component, Callback, Callback)" />
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static Callback<T> Latest<T>(Component target, Callback<T> held, Callback<T> handed) =>
        new(Holds(target, held.Handler, handed.Handler, out var now) ? now : LatestHandler.Over<T>(target, handed.Handler!));

    /// <inheritdoc cref="Latest(Component, Callback, Callback)" />
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static Callback<T1, T2> Latest<T1, T2>(Component target, Callback<T1, T2> held, Callback<T1, T2> handed) =>
        new(Holds(target, held.Handler, handed.Handler, out var now) ? now : LatestHandler.Over<T1, T2>(target, handed.Handler!));

    /// <summary>What <paramref name="target" />, the instance a key kept, holds of the callback the chain wrote on <paramref name="from" />.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static Callback Carried(Component target, Callback held, Component from, Callback written) =>
        Latest(target, held, new Callback(HandedTo(from, written.Handler)));

    /// <inheritdoc cref="Carried(Component, Callback, Component, Callback)" />
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static Callback<T> Carried<T>(Component target, Callback<T> held, Component from, Callback<T> written) =>
        Latest(target, held, new Callback<T>(HandedTo(from, written.Handler)));

    /// <inheritdoc cref="Carried(Component, Callback, Component, Callback)" />
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static Callback<T1, T2> Carried<T1, T2>(Component target, Callback<T1, T2> held, Component from, Callback<T1, T2> written) =>
        Latest(target, held, new Callback<T1, T2>(HandedTo(from, written.Handler)));

    /// <summary>What <paramref name="target" /> holds once its chain has ended: nothing where no step handed a callback over this render.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static Callback Settled(Component target, Callback held) => Lapsed(target, held.Handler) ? default : held;

    /// <inheritdoc cref="Settled(Component, Callback)" />
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static Callback<T> Settled<T>(Component target, Callback<T> held) => Lapsed(target, held.Handler) ? default : held;

    /// <inheritdoc cref="Settled(Component, Callback)" />
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static Callback<T1, T2> Settled<T1, T2>(Component target, Callback<T1, T2> held) => Lapsed(target, held.Handler) ? default : held;

    /// <summary>
    ///     Has <paramref name="target" /> drawn again with its parent, without counting as a change of its properties: it was
    ///     handed a function it draws with, whose answer only drawing shows.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static void DrawAgain(Component target) => target.DrawAgainInternal();

    private static Delegate? Waiting(Component target, Delegate? held)
    {
        if (LatestHandler.Of(target, held) is not { } latest)
        {
            return null;
        }

        latest.Written = false;
        return held;
    }

    // Whether `now` is what the target holds: nothing handed over, a callback a component that is never served from its
    // render holds as it is, or the delegate it has, running the one handed over. False when it needs one of its own.
    private static bool Holds(Component target, Delegate? held, Delegate? handed, out Delegate? now)
    {
        if (handed is null)
        {
            now = Waiting(target, held);
            return true;
        }

        if (LatestHandler.Swap(target, held, handed))
        {
            now = held;
            return true;
        }

        now = handed;
        if (LiveRenderContext.CurrentSync is null || !target.MayKeepItsRenderInternal)
        {
            return true;
        }

        target.DrawAgainInternal();
        return false;
    }

    private static Delegate? HandedTo(Component from, Delegate? written) => LatestHandler.Of(from, written) switch
    {
        null => written,
        { Written: true } latest => latest.Inner,
        _ => null,
    };

    private static bool Lapsed(Component target, Delegate? held)
    {
        if (LatestHandler.Of(target, held) is not { Written: false })
        {
            return false;
        }

        target.DrawAgainInternal();
        return true;
    }
}
