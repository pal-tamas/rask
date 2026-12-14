using System.ComponentModel;

namespace Rask;

/// <summary>
///     The server's half of <see cref="OffThreadAttribute" />: an <c>[OffThread]</c> method handed to the thread pool, so
///     the live session that called it keeps answering while it works. Called by the interceptor the build writes at
///     every call site; you call the method, not this.
/// </summary>
/// <remarks>
///     A browser has one thread and no pool to hand the method to: a page with a worker sends the call there instead,
///     and anywhere else in a browser — a prerender pass, a test — the method runs where it is called, as it did before.
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class OffThreadPool
{
    /// <summary>Runs <paramref name="work" /> on the thread pool and hands back its result.</summary>
    /// <typeparam name="TResult">What the method hands back.</typeparam>
    /// <param name="work">The method's call, given the call's cancellation.</param>
    /// <param name="cancellationToken">The call's cancellation; an empty one takes the work in progress's.</param>
    /// <returns>The method's task.</returns>
    public static Task<TResult> Run<TResult>(Func<CancellationToken, Task<TResult>> work, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(work);
        var token = Ambient.Or(cancellationToken);
        return OperatingSystem.IsBrowser() ? Here(work, token) : Pooled(work, token);
    }

    /// <summary>Runs <paramref name="work" /> on the thread pool.</summary>
    /// <param name="work">The method's call, given the call's cancellation.</param>
    /// <param name="cancellationToken">The call's cancellation; an empty one takes the work in progress's.</param>
    /// <returns>The method's task.</returns>
    public static Task Run(Func<CancellationToken, Task> work, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(work);
        var token = Ambient.Or(cancellationToken);
        return OperatingSystem.IsBrowser() ? Here(work, token) : Pooled(work, token);
    }

    // The token is opened as the work in progress's, so Current.Cancellation inside the method is the call's — as a
    // dispatch opened it for a handler.
    private static async Task<TResult> Here<TResult>(Func<CancellationToken, Task<TResult>> work, CancellationToken token)
    {
        using var cancellation = Ambient.Enter(token);
        return await work(token);
    }

    private static async Task Here(Func<CancellationToken, Task> work, CancellationToken token)
    {
        using var cancellation = Ambient.Enter(token);
        await work(token);
    }

    private static Task<TResult> Pooled<TResult>(Func<CancellationToken, Task<TResult>> work, CancellationToken token) =>
        Task.Run(() => Here(work, token), token);

    private static Task Pooled(Func<CancellationToken, Task> work, CancellationToken token) =>
        Task.Run(() => Here(work, token), token);
}
