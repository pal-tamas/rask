namespace Rask;

/// <summary>
///     A <see cref="SynchronizationContext" /> that carries the cancellation of the work it runs: the renderer's, for the
///     component whose lifecycle hook runs under it.
/// </summary>
/// <remarks>
///     <see cref="Ambient.CancellationToken" /> asks the current context when nothing was pushed in the flow — the
///     thread's own, so two hooks running side by side, in one host or in two, each find their own.
/// </remarks>
internal interface ICancellingContext
{
    /// <summary>The cancellation of the work running under this context.</summary>
    CancellationToken CancellationToken { get; }
}
