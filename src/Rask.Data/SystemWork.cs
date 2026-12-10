namespace Rask.Data;

/// <summary>
///     Work the framework runs as the system — nobody's: a migration's data step, a job nobody enqueued (a recurring job,
///     work at startup, one enqueued by other system work), and each tenant's turn of
///     <c>Tenant.Where(…).ForEach(t =&gt; …)</c>. Read as <c>Current.IsSystem</c>.
/// </summary>
/// <remarks>
///     Nobody is signed in to it — <c>Current.Principal</c> is <see langword="null" /> — and an aggregate's
///     <c>[Authorize]</c> is not asked of its writes, as a dispatched request nobody sent is not checked
///     (<c>IDispatchPrincipal</c>). The check that matters was made where the work was started: by the operator who
///     deployed the migration, the schedule the app declares, or a person's own request that enqueued it.
/// </remarks>
internal static class SystemWork
{
    private static readonly AsyncLocal<bool> Running = new();

    /// <summary>Whether the work in flight is the system's.</summary>
    internal static bool IsRunning => Running.Value;

    /// <summary>
    ///     Runs the work in flight as the system until disposed — or, for <see langword="false" />, as anybody's but the
    ///     system's: a job a user enqueued, run on the processor's own flow.
    /// </summary>
    /// <param name="system">Whether the work is the system's.</param>
    internal static Scope Use(bool system = true)
    {
        var previous = Running.Value;
        Running.Value = system;
        return new Scope(previous);
    }

    /// <summary>Puts the previous answer back.</summary>
    internal readonly struct Scope(bool previous) : IDisposable
    {
        public void Dispose() => Running.Value = previous;
    }
}
