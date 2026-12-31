using Rask.Core.Authorization;

namespace Rask.Core;

/// <summary>
///     What runs when something happens: a click on a tag, or an event of a component of yours. A caller gives it a method or a lambda,
///     waiting or not, and the page is drawn again when it is done.
/// </summary>
/// <remarks>
///     <para>
///         Declare it as a property, never nullable, and raise it with <c>Invoke</c>. Where the caller gave nothing, nothing happens. With a
///         value it is a <c>Callback&lt;int&gt;</c>, with two a <c>Callback&lt;int, string&gt;</c>.
///     </para>
///     <code source="CallbackRatingDemo.cs">https://rask.sh/docs/guides/callbacks/</code>
///     <para><b>The events of a tag</b></para>
///     <para>
///         Every tag has every event the browser has, under the web's own name: <c>click</c> is <c>OnClick</c>, <c>dblclick</c> is
///         <c>OnDblClick</c>. The handler may take the event, with the web's names in it.
///     </para>
///     <code><![CDATA[
/// public sealed partial class Pad : Component
/// {
///     private double _x;
///     private string _key = "";
///
///     protected override Component? Render() =>
///         Div.TabIndex(0)
///             .OnMouseMove(e => _x = e.OffsetX)
///             .OnKeyDown(e => _key = e.Key is Keys.Escape ? "" : e.Key)
///             .OnPaste(e => _key = e.ClipboardData?.GetData("text/plain") ?? "")
///             [$"{_x} {_key}"];
/// }
///     ]]></code>
///     <para>What has scrolled, played or been typed is read from the target: <c>e.Target.ScrollTop</c>, <c>e.Target.CurrentTime</c>.</para>
///     <code source="EventsDemo.cs">https://rask.sh/docs/guides/callbacks/</code>
///     <code source="EventsClickDemo.cs">https://rask.sh/docs/guides/callbacks/</code>
///     <code source="EventsInputDemo.cs">https://rask.sh/docs/guides/callbacks/</code>
///     <code source="EventsSelectDemo.cs">https://rask.sh/docs/guides/callbacks/</code>
///     <code source="EventsFormDemo.cs">https://rask.sh/docs/guides/callbacks/</code>
///     <para><b>Whose work it is</b></para>
///     <para>
///         A lambda belongs to the component that wrote it, however far it was handed down. An editor may be gone from the page while the
///         page that opened it is still saving: the save goes on. When the page itself is left, what its handlers wait for is cancelled.
///     </para>
///     <para><b>The common mistake</b></para>
///     <para>
///         An <c>Action&lt;int&gt;</c> or a <c>Func&lt;Task&gt;</c> as the property. The caller cannot chain it, and the page is not drawn
///         again when it ran. A part the caller draws is another thing, an <c>Fn&lt;Product, Component&gt;</c>.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// public sealed partial class Stars : Component
/// {
///     public int Value { get; set; }
///     public Callback<int> OnRate { get; set; }
///
///     protected override Component? Render() =>
///         Div[Enumerable.Range(1, 5).Select(i => Button.Key(i).OnClick(() => Rate(i))[i <= Value ? "★" : "☆"])];
///
///     private async Task Rate(int stars) => await OnRate.Invoke(stars);
/// }
///
/// public sealed partial class Review : Component
/// {
///     private int _stars;
///
///     protected override Component? Render() => [Stars.Value(_stars).OnRate(n => _stars = n), P[$"{_stars} of 5"]];
/// }
///     ]]></code>
/// </example>
/// <page address="callbacks" description="Handle a click or any browser event in C#, and give a component events of its own with Callback: declaring, raising, typed event data and cancellation." steps="none" title="Handlers and callbacks" group="Frontend" order="2" search="Event handlers and callbacks of C# components" />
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
    public ValueTask Invoke()
    {
        HandlerRecord.Ran(_handler);
        return _handler switch
        {
            Action syncHandler => Run(syncHandler),
            Func<Task> asyncHandler => Await(asyncHandler()),
            null => default,
            _ => throw Unexpected(_handler),
        };
    }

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

    /// <inheritdoc cref="Callback.Handler" />
    [System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
    public Delegate? Handler => _handler;

    /// <inheritdoc cref="Callback.HasValue" />
    public bool HasValue => _handler is not null;

    /// <inheritdoc cref="Callback.Invoke" />
    /// <param name="arg">The argument the event carries.</param>
    public ValueTask Invoke(T arg)
    {
        HandlerRecord.Ran(_handler);
        return _handler switch
        {
            Action<T> syncHandler => Run(syncHandler, arg),
            Func<T, Task> asyncHandler => Callback.Await(asyncHandler(arg)),
            Action ignoring => Run(ignoring),
            Func<Task> ignoringAsync => Callback.Await(ignoringAsync()),
            null => default,
            _ => throw Callback.Unexpected(_handler),
        };
    }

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
    public ValueTask Invoke(T1 arg1, T2 arg2)
    {
        HandlerRecord.Ran(_handler);
        return _handler switch
        {
            Action<T1, T2> syncHandler => Run(syncHandler, arg1, arg2),
            Func<T1, T2, Task> asyncHandler => Callback.Await(asyncHandler(arg1, arg2)),
            null => default,
            _ => throw Callback.Unexpected(_handler),
        };
    }

    private static ValueTask Run(Action<T1, T2> sync, T1 arg1, T2 arg2)
    {
        sync(arg1, arg2);
        return default;
    }
}
