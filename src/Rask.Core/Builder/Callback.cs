using Rask.Core.Authorization;

namespace Rask.Core;

/// <summary>
///     A handler slot: the sync or the async form of one event, held as one property.
/// </summary>
/// <remarks>
///     <para>
///         Two jobs, and the second is what earns the type. First, it collapses a pair — an event used to
///         be exposed as <c>OnClick</c> (<c>Action?</c>) beside <c>OnClickAsync</c> (<c>Func&lt;Task&gt;?</c>)
///         over ONE storage slot, with a "sync wins" tiebreak at runtime and an error diagnostic to stop
///         you setting both. One property makes that unrepresentable rather than diagnosed.
///     </para>
///     <para>
///         Second, it is NOT a delegate type, and that is what lets a chain step keep the property's name.
///         C# member lookup stops at a delegate-typed property when it resolves <c>x.OnClick(fn)</c> and
///         reads the call as a delegate INVOCATION (CS1593), so extension methods are never considered.
///         A non-invocable, non-delegate member falls through to extension lookup instead — which is what
///         lets the chain receive on the COMPONENT rather than on a wrapper over it.
///     </para>
///     <para>
///         Declare an event non-nullable and fire it with a plain await:
///         <c>public Callback OnClick { get; set; }</c> … <c>await OnClick.Invoke();</c>. An unset slot is
///         a no-op, and it is never a required chain step — the chain setter stays optional.
///     </para>
///     <para>
///         <see cref="Invoke" /> returns a <see cref="ValueTask" /> that is already complete when there is
///         nothing to wait for, so a synchronous handler runs inline and never acquires an asynchronous
///         hop it did not have: no <c>Task</c>, no closure, no state machine. That is the whole reason it
///         is not modelled on Blazor's <c>EventCallback</c>, whose <c>InvokeAsync</c> always hands back a
///         <c>Task</c>.
///     </para>
///     <para>
///         The delegate is stored bare rather than adapted, so the runtime's handler dispatch keeps
///         type-switching on the shape it always did, and a sync handler stays a <c>System.Action</c> all
///         the way down.
///     </para>
/// </remarks>
public readonly struct Callback
{
    private readonly Delegate? _handler;

    /// <summary>Wraps a synchronous handler.</summary>
    public Callback(Action handler) => _handler = HandlerGuard.Guard(handler);

    /// <summary>Wraps an asynchronous handler, awaited by the renderer before it repaints.</summary>
    /// <remarks>
    ///     Outranks the <see cref="ValueTask" /> shape because an <c>async</c> lambda converts to both equally well
    ///     (CS0121); a lambda that returns a <see cref="ValueTask" /> can only reach that one.
    /// </remarks>
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    public Callback(Func<Task> handler) => _handler = HandlerGuard.Guard(handler);

    /// <summary>
    ///     Wraps a handler that returns a <see cref="ValueTask" /> — most often another callback forwarded:
    ///     <c>.OnClick(() =&gt; OnRate.Invoke(i))</c>.
    /// </summary>
    public Callback(Func<ValueTask> handler) => _handler = ValueTaskHandler.Adapt(HandlerGuard.Guard(handler));

    internal Callback(Delegate? handler) => _handler = handler;

    /// <summary>The delegate this slot holds. Machinery — invoke the callback instead.</summary>
    /// <remarks>
    ///     Public because the generated setters and the element event store are emitted into, or live in,
    ///     other assemblies and have to reach it; hidden from completion because a handler is meant to be
    ///     called through <see cref="Invoke" />, which is what keeps the sync path off the async one.
    /// </remarks>
    [System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
    public Delegate? Handler => _handler;

    /// <summary>Whether a handler was actually wired.</summary>
    public bool HasValue => _handler is not null;

    /// <summary>
    ///     Runs the handler and returns what to await: an already-completed <see cref="ValueTask" /> for a
    ///     synchronous handler (which has run by the time this returns) and for an unset one, and the
    ///     handler's own task for an asynchronous one.
    /// </summary>
    public ValueTask Invoke() => _handler switch
    {
        Action syncHandler => Run(syncHandler),
        Func<Task> asyncHandler => Await(asyncHandler()),
        null => default,
        _ => throw Unexpected(_handler),
    };

    private static ValueTask Run(Action sync)
    {
        sync();
        return default;
    }

    // A handler that hands back a null Task has nothing to wait for — the same answer as a synchronous one.
    internal static ValueTask Await(Task? task) => task is null ? default : new ValueTask(task);

    internal static InvalidOperationException Unexpected(Delegate handler) =>
        new($"A callback slot holds an unsupported delegate shape '{handler.GetType()}'.");
}

/// <inheritdoc cref="Callback" />
/// <typeparam name="T">The argument the event carries.</typeparam>
public readonly struct Callback<T>
{
    private readonly Delegate? _handler;

    /// <inheritdoc cref="Callback(Action)" />
    public Callback(Action<T> handler) => _handler = HandlerGuard<T>.Guard(handler);

    /// <inheritdoc cref="Callback(Func{Task})" />
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    public Callback(Func<T, Task> handler) => _handler = HandlerGuard<T>.Guard(handler);

    /// <summary>A handler that does not need the argument: <c>.OnClick(() =&gt; n++)</c>, stored as it is.</summary>
    public Callback(Action handler) => _handler = HandlerGuard.Guard(handler);

    /// <summary>An asynchronous handler that does not need the argument.</summary>
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    public Callback(Func<Task> handler) => _handler = HandlerGuard.Guard(handler);

    /// <inheritdoc cref="Callback(Func{ValueTask})" />
    public Callback(Func<T, ValueTask> handler) => _handler = ValueTaskHandler<T>.Adapt(HandlerGuard<T>.Guard(handler));

    /// <summary>A <see cref="ValueTask" />-returning handler that does not need the argument.</summary>
    public Callback(Func<ValueTask> handler) => _handler = ValueTaskHandler.Adapt(HandlerGuard.Guard(handler));

    internal Callback(Delegate? handler) => _handler = handler;

    /// <summary>
    /// A component's argument-less event forwarded to one that carries an argument — a
    /// <c>Callback OnClick</c> handed to a button's <c>.OnClick(OnClick)</c>, which ignores the event.
    /// </summary>
    public static implicit operator Callback<T>(Callback callback) => new(callback.Handler);

    /// <summary>A component's command handed to an event that carries an argument: <c>.OnClick(Save)</c> sends it.</summary>
    public static implicit operator Callback<T>(Command command)
    {
        ArgumentNullException.ThrowIfNull(command);
        return new Callback<T>(command.Send);
    }

    /// <inheritdoc cref="Callback.Handler" />
    [System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
    public Delegate? Handler => _handler;

    /// <inheritdoc cref="Callback.HasValue" />
    public bool HasValue => _handler is not null;

    /// <inheritdoc cref="Callback.Invoke" />
    /// <param name="arg">The argument the event carries.</param>
    public ValueTask Invoke(T arg) => _handler switch
    {
        Action<T> syncHandler => Run(syncHandler, arg),
        Func<T, Task> asyncHandler => Callback.Await(asyncHandler(arg)),
        Action ignoring => Run(ignoring),
        Func<Task> ignoringAsync => Callback.Await(ignoringAsync()),
        null => default,
        _ => throw Callback.Unexpected(_handler),
    };

    private static ValueTask Run(Action<T> sync, T arg)
    {
        sync(arg);
        return default;
    }

    private static ValueTask Run(Action sync)
    {
        sync();
        return default;
    }
}

/// <inheritdoc cref="Callback" />
/// <remarks>
///     No property in the framework needs two arguments today. It exists so that a component AUTHOR's own
///     two-argument handler has somewhere to go: with the chain receiving on the component, a bare
///     <c>Action&lt;A, B&gt;?</c> property would swallow its own setter (CS1593) and its step would be
///     permanently unreachable. Anything beyond two arguments is reported rather than guessed at.
/// </remarks>
/// <typeparam name="T1">The first argument the event carries.</typeparam>
/// <typeparam name="T2">The second argument the event carries.</typeparam>
public readonly struct Callback<T1, T2>
{
    private readonly Delegate? _handler;

    /// <inheritdoc cref="Callback(Action)" />
    public Callback(Action<T1, T2> handler) => _handler = HandlerGuard<T1, T2>.Guard(handler);

    /// <inheritdoc cref="Callback(Func{Task})" />
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    public Callback(Func<T1, T2, Task> handler) => _handler = HandlerGuard<T1, T2>.Guard(handler);

    /// <inheritdoc cref="Callback(Func{ValueTask})" />
    public Callback(Func<T1, T2, ValueTask> handler) => _handler = ValueTaskHandler<T1, T2>.Adapt(HandlerGuard<T1, T2>.Guard(handler));

    internal Callback(Delegate? handler) => _handler = handler;

    /// <inheritdoc cref="Callback.Handler" />
    [System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
    public Delegate? Handler => _handler;

    /// <inheritdoc cref="Callback.HasValue" />
    public bool HasValue => _handler is not null;

    /// <inheritdoc cref="Callback.Invoke" />
    /// <param name="arg1">The first argument the event carries.</param>
    /// <param name="arg2">The second argument the event carries.</param>
    public ValueTask Invoke(T1 arg1, T2 arg2) => _handler switch
    {
        Action<T1, T2> syncHandler => Run(syncHandler, arg1, arg2),
        Func<T1, T2, Task> asyncHandler => Callback.Await(asyncHandler(arg1, arg2)),
        null => default,
        _ => throw Callback.Unexpected(_handler),
    };

    private static ValueTask Run(Action<T1, T2> sync, T1 arg1, T2 arg2)
    {
        sync(arg1, arg2);
        return default;
    }
}
