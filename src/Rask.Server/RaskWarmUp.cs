using System.Diagnostics;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Rask.Auth;
using Rask.Core;

namespace Rask.Server;

/// <summary>
///     The work a host does the first time something is used, done as it starts, before it listens: the hot queries Rask
///     itself owns compiled, the key ring that signs the cookies loaded, and the page a first visitor opens rendered once,
///     server-side, for nobody. So <c>/health</c> (and <c>/version</c>) answer once it is done, and the first person after
///     a deploy is not the one who pays for it.
/// </summary>
/// <remarks>
///     <para>
///         Eszaf, 2026-12-22: the first sign-in on a fresh host took 0.9 s with the box quiet and up to 70 s with its CPU
///         starved: the first query compiled, the first render's code compiled, the first cookie signed, all of it on
///         the first request. Done here, it adds about as much to the start, which <c>rask deploy</c> and an E2E host
///         already wait for.
///     </para>
///     <para>
///         In <see cref="StartingAsync" />, which the host runs for every lifecycle service before any hosted service
///         starts, the web server among them, and in the order they were registered. A <c>RaskApp</c> registers this one
///         last, after the start's migrations (<c>MigrateOnStart</c>).
///     </para>
///     <para>
///         It needs no data, and copes with a database that has no schema yet: an E2E host makes its schema after it
///         answers. The model of each context is built (that needs no database); a query runs only where the schema is
///         there, reads, and writes nothing (<see cref="IWarmUp" />). The page is the sign-in page when the app has
///         accounts, and otherwise a path no route answers, which renders the app's layouts around its not-found page.
///         Each step is isolated: one that fails is reported and the start goes on, and all of them together have
///         <see cref="Budget" />.
///     </para>
/// </remarks>
internal sealed partial class RaskWarmUp(IServiceProvider services, ILogger<RaskWarmUp> logger) : IHostedLifecycleService
{
    /// <summary>The longest the warm-up holds the start up: past it, the rest is left to the first requests.</summary>
    internal static readonly TimeSpan Budget = TimeSpan.FromSeconds(30);

    // A path no app's route is likely to answer, for an app without a sign-in page.
    internal const string NotFoundPath = "/.rask/warm-up";

    private RaskRootSelector? _selector;
    private string _pathBase = "";

    /// <summary>The pages MapRask mapped, which the warm-up renders one of.</summary>
    internal void Mount(RaskRootSelector selector, string pathBase)
    {
        if (_selector is not null)
        {
            return;
        }

        _selector = selector;
        _pathBase = pathBase;
    }

    /// <summary>The path the warm-up rendered, once it has: for the tests.</summary>
    internal string? Rendered { get; private set; }

    public async Task StartingAsync(CancellationToken cancellationToken)
    {
        // A test running the app's Program.cs (Rendered.Visit) serves nothing, so nobody is waiting on its health.
        if (AppCapture.Current is not null)
        {
            return;
        }

        using var budget = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        budget.CancelAfter(Budget);
        var started = Stopwatch.GetTimestamp();

        foreach (var step in services.GetServices<IWarmUp>())
        {
            await Step(step.Name, step.WarmUp, budget.Token).ConfigureAwait(false);
        }

        await Step("cookie key ring", static (services, _) =>
        {
            var protector = services.GetRequiredService<IDataProtectionProvider>().CreateProtector("Rask.WarmUp");
            protector.Unprotect(protector.Protect(new byte[] { 0 }));
            return Task.CompletedTask;
        }, budget.Token).ConfigureAwait(false);

        await Step("first page", RenderPage, budget.Token).ConfigureAwait(false);

        var elapsed = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        WarmedUp(logger, elapsed);
    }

    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StartedAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StoppingAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StoppedAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    private Task Step(string name, Func<CancellationToken, Task> work, CancellationToken cancellationToken) =>
        Step(name, (_, token) => work(token), cancellationToken);

    private async Task Step(string name, Func<IServiceProvider, CancellationToken, Task> work, CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return;
        }

        var started = Stopwatch.GetTimestamp();
        try
        {
            await work(services, cancellationToken).ConfigureAwait(false);
            var elapsed = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            StepDone(logger, name, elapsed);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            StepOutOfTime(logger, name, Budget.TotalSeconds);
        }
#pragma warning disable CA1031 // A warm-up that fails leaves its work to the first request, which reports it there too.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            StepFailed(logger, ex, name);
        }
    }

    // The first GET's own path, from the sign-in or not-found page's route to the written document, in a request of
    // nobody's: anonymous, no cookie, its body thrown away, and the session it opens removed once it is written.
    private async Task RenderPage(IServiceProvider root, CancellationToken cancellationToken)
    {
        if (_selector is not { } selector)
        {
            return;
        }

        var path = AuthUser.Exists && root.GetService<AuthOptions>() is { } auth ? auth.LoginPath : NotFoundPath;

        // A page can answer with a redirect of its own (to its language's address, to the sign-in page): followed, as a
        // browser would, a few times at most.
        for (var hop = 0; hop < 3 && path is not null; hop++)
        {
            var scope = root.CreateAsyncScope();
            await using (scope.ConfigureAwait(false))
            {
                var context = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
                context.Request.Method = HttpMethods.Get;
                context.Request.Scheme = "http";
                context.Request.Host = new HostString("localhost");
                // Under the path base, as MapRask maps its pages (the handler takes it off again).
                context.Request.Path = _pathBase + path;
                context.Response.Body = Stream.Null;
                context.RequestAborted = cancellationToken;

                LiveSession? opened = null;
                try
                {
                    await RaskEndpointExtensions.ServePageAsync(context, selector, _pathBase, session => opened = session)
                        .ConfigureAwait(false);
                }
                finally
                {
                    // At once, not after the grace an unconnected page gets: a session left open would hear the app's
                    // published events, and its components would handle them, for a page nobody has.
                    if (opened is not null)
                    {
                        await root.GetRequiredService<LiveSessionStore>().RemoveAsync(opened.Id).ConfigureAwait(false);
                    }
                }

                if (context.Response.StatusCode is < 300 or >= 400)
                {
                    Rendered = path;
                    return;
                }

                path = LocalPath(context.Response.Headers.Location.ToString());
            }
        }
    }

    // The path of a redirect to this app, without its path base and query; null for one that leaves the app.
    private string? LocalPath(string location)
    {
        if (!location.StartsWith('/') || location.StartsWith("//", StringComparison.Ordinal))
        {
            return null;
        }

        var end = location.AsSpan().IndexOfAny('?', '#');
        var path = end < 0 ? location : location[..end];
        return _pathBase.Length > 0 && path.StartsWith(_pathBase, StringComparison.Ordinal) ? path[_pathBase.Length..] : path;
    }

    [LoggerMessage(Level = LogLevel.Debug, Message = "Warmed up {Step} in {Elapsed:0} ms.")]
    private static partial void StepDone(ILogger logger, string step, double elapsed);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Warmed up in {Elapsed:0} ms, before the host listens.")]
    private static partial void WarmedUp(ILogger logger, double elapsed);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Warming up {Step} at start failed, so the first request that needs it does that work instead.")]
    private static partial void StepFailed(ILogger logger, Exception exception, string step);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Warming up {Step} at start took longer than the {Budget:0} s the warm-up has; the first request does "
                  + "the rest instead.")]
    private static partial void StepOutOfTime(ILogger logger, string step, double budget);
}
