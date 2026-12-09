namespace Rask.Data;

/// <summary>
///     Work the framework runs as the system, nobody's: each tenant's turn of <c>Tenant.Where(…).ForEach(t =&gt; …)</c>.
///     Nobody is signed in to it — <c>Current.Principal</c> is <see langword="null" /> — and an aggregate's <c>[Authorize]</c>
///     is not asked of its writes, as a dispatched request nobody sent is not checked (<c>IDispatchPrincipal</c>).
/// </summary>
/// <remarks>
///     The check that matters was made where the walk was started: a schedule, a migration's data step, or a person's own
///     request that was let start it.
/// </remarks>
internal static class SystemWork
{
    private static readonly AsyncLocal<bool> Running = new();

    /// <summary>Whether the work in flight is the system's.</summary>
    internal static bool IsRunning => Running.Value;

    /// <summary>Runs the work in flight as the system until disposed.</summary>
    internal static Scope Use()
    {
        var previous = Running.Value;
        Running.Value = true;
        return new Scope(previous);
    }

    /// <summary>Puts the previous answer back.</summary>
    internal readonly struct Scope(bool previous) : IDisposable
    {
        public void Dispose() => Running.Value = previous;
    }
}
