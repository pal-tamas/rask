namespace Rask.Core.Live;

/// <summary>
///     Where the <c>OnRendered</c> and <c>OnFirstRender</c> hooks of one walk go on after an await: in the page's turn
///     (<see cref="PageTurn" />), as every other stretch of the page's code, and knowing which render they followed — so a
///     hook that asks for a render after each render is told from a timer, and is slowed and named like any other loop.
/// </summary>
/// <remarks>
///     One for all the hooks of a walk, and kept by the session for the next walk as deep: a component that has none pays
///     nothing. It asks for no render itself — the end of the hook does (<see cref="Component" />'s AfterRendered).
/// </remarks>
internal sealed class RenderedHooksContext(PageTurn turn, int depth) : SynchronizationContext, IHookContext
{
    /// <inheritdoc />
    public int Depth { get; } = depth;

    /// <inheritdoc />
    public PageTurn Turn { get; } = turn;

    /// <inheritdoc />
    // Never: one context serves all the hooks of a walk, and of the next one as deep, so asks counted here are not one
    // hook's. What a poll begun in OnFirstRender asks for stays one deeper than that render, which grows into no row.
    public bool Polls() => false;

    /// <inheritdoc />
    public override SynchronizationContext CreateCopy() => this;

    /// <inheritdoc />
    public override void Post(SendOrPostCallback d, object? state) =>
        ThreadPool.UnsafeQueueUserWorkItem(static work => work.Hooks.Continue(work.Callback, work.State), (Hooks: this, Callback: d, State: state), preferLocal: false);

    /// <inheritdoc />
    public override void Send(SendOrPostCallback d, object? state) => d(state);

    private void Continue(SendOrPostCallback d, object? state)
    {
        using var mine = PageTurn.Take(Turn, by: null, "an OnRendered hook");
        var previous = Current;
        SetSynchronizationContext(this);
        try { d(state); }
        finally { SetSynchronizationContext(previous); }
    }
}
