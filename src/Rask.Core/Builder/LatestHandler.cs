namespace Rask.Core;

/// <summary>
///     The callback a component was handed, as every render of its parent hands it: one delegate that runs the latest.
/// </summary>
/// <remarks>
///     <para>
///         A component whose only changed input is a callback is not drawn again, so what it drew — an element's handler,
///         a component it handed the callback on to — still holds the delegate of the render it was drawn in. That
///         delegate is this one's, the same for as long as the component keeps being handed a callback of one shape, and
///         each render of the parent only swaps what it runs: the next press acts on the row as it was read last, and
///         nothing is drawn for it.
///     </para>
///     <para>
///         The page's handler slots hold the callback itself, read out as the walk registers it (<see cref="Now" />), so
///         a callback over another row is another handler to a press read from an older page, exactly as if the component
///         had been drawn again (Component.StaleEvents.cs).
///     </para>
/// </remarks>
internal sealed class LatestHandler : IHandlerAdapter
{
    private readonly Component _of;

    private LatestHandler(Component of, Delegate handler)
    {
        _of = of;
        Inner = handler;
    }

    /// <summary>The callback handed over last.</summary>
    public Delegate Inner { get; private set; }

    /// <summary>Whether this render's chain has handed one over; until it does, what is held is the last render's.</summary>
    internal bool Written { get; set; } = true;

    /// <summary>What <paramref name="held" />, a callback <paramref name="component" /> holds, runs the latest of; null when it is the callback itself.</summary>
    internal static LatestHandler? Of(Component component, Delegate? held) =>
        held?.Target is LatestHandler latest && ReferenceEquals(latest._of, component) ? latest : null;

    /// <summary>The callback <paramref name="handler" /> runs now, out of every component it was handed on through.</summary>
    internal static Delegate Now(Delegate handler)
    {
        while (handler.Target is LatestHandler latest)
        {
            handler = latest.Inner;
        }

        return handler;
    }

    /// <summary>
    ///     Takes <paramref name="handler" /> in place of the callback <paramref name="held" /> runs. False when it cannot:
    ///     <paramref name="component" /> held none, or one of another shape.
    /// </summary>
    internal static bool Swap(Component component, Delegate? held, Delegate handler)
    {
        if (Of(component, held) is not { } latest || held!.GetType() != handler.GetType())
        {
            return false;
        }

        latest.Inner = handler;
        latest.Written = true;
        return true;
    }

    /// <summary>One delegate for <paramref name="handler" /> and every callback of its shape handed over after it.</summary>
    internal static Delegate Over(Component component, Delegate handler) => handler switch
    {
        Action => new Action(new LatestHandler(component, handler).Run),
        Func<Task> => new Func<Task>(new LatestHandler(component, handler).RunAsync),
        _ => handler,
    };

    /// <inheritdoc cref="Over(Component, Delegate)" />
    internal static Delegate Over<T>(Component component, Delegate handler) => handler switch
    {
        Action<T> => new Action<T>(new LatestHandler(component, handler).Run),
        Func<T, Task> => new Func<T, Task>(new LatestHandler(component, handler).RunAsync),
        _ => Over(component, handler),
    };

    /// <inheritdoc cref="Over(Component, Delegate)" />
    internal static Delegate Over<T1, T2>(Component component, Delegate handler) => handler switch
    {
        Action<T1, T2> => new Action<T1, T2>(new LatestHandler(component, handler).Run),
        Func<T1, T2, Task> => new Func<T1, T2, Task>(new LatestHandler(component, handler).RunAsync),
        _ => handler,
    };

    private void Run() => ((Action)Inner)();

    private void Run<T>(T arg) => ((Action<T>)Inner)(arg);

    private void Run<T1, T2>(T1 arg1, T2 arg2) => ((Action<T1, T2>)Inner)(arg1, arg2);

    private Task RunAsync() => ((Func<Task>)Inner)();

    private Task RunAsync<T>(T arg) => ((Func<T, Task>)Inner)(arg);

    private Task RunAsync<T1, T2>(T1 arg1, T2 arg2) => ((Func<T1, T2, Task>)Inner)(arg1, arg2);
}
