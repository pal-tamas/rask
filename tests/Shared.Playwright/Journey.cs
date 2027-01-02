using Microsoft.Playwright;

namespace Rask.Tests.Playwright;

/// <summary>
///     One user flow through an area of an app: a browser context of its own (its own cookies, storage and
///     IndexedDB database), one page, and named steps run in order that stop at the first one that fails.
/// </summary>
/// <remarks>
///     <para>
///         The browser E2E suites are written as journeys rather than one test per assertion
///         (contributing/gates.md, "Browser journeys"): a page booting the WebAssembly runtime or a live socket costs seconds, and a flow
///         a user walks pays it once rather than once per check. Each journey is a test CLASS, so xUnit runs the
///         journeys side by side, each over a host of its own (an <c>IClassFixture</c>).
///     </para>
///     <para>
///         A trace is recorded throughout and kept ONLY when a step fails, next to a screenshot, the page's HTML
///         and its console, under <c>TestResults/E2E/&lt;suite&gt;/&lt;journey&gt;</c> — the folder the CI gate
///         uploads from a red run. A green journey writes nothing.
///     </para>
/// </remarks>
public sealed class Journey : IAsyncDisposable
{
    // A call into the page has no timeout of its own: one that waits for what never comes ends here, by name, and not with its whole run. No step is near it.
    private static readonly TimeSpan HangCeiling = TimeSpan.FromMinutes(5);

    private readonly string _suite;
    private readonly string _name;
    private readonly List<string> _console = [];
    private int _step;
    private bool _failed;

    private Journey(string suite, string name, IBrowserContext context, IPage page)
    {
        _suite = suite;
        _name = name;
        Context = context;
        Page = page;
        page.Console += (_, message) => Record($"[{message.Type}] {message.Text}");
        page.PageError += (_, error) => Record($"[pageerror] {error}");
    }

    /// <summary>The journey's own browser context.</summary>
    public IBrowserContext Context { get; }

    /// <summary>The journey's page, opened in <see cref="Context" />.</summary>
    public IPage Page { get; }

    /// <summary>What the page wrote to its console so far, for a step that explains a failure with it.</summary>
    public IReadOnlyList<string> Console
    {
        get
        {
            lock (_console)
            {
                return [.. _console];
            }
        }
    }

    /// <summary>
    ///     Opens a journey: a new context of <paramref name="browser" /> (shaped by <paramref name="options" />,
    ///     then by <paramref name="prepare" /> before its page exists, for an init script), tracing, and one page.
    /// </summary>
    public static async Task<Journey> StartAsync(
        IBrowser browser,
        string suite,
        string name,
        BrowserNewContextOptions? options = null,
        Func<IBrowserContext, Task>? prepare = null)
    {
        var context = await browser.NewContextAsync(options);
        if (prepare is not null)
        {
            await prepare(context);
        }

        // DOM snapshots, not a screenshot per action: a dozen journeys share a four-core runner, and the
        // snapshots are what the trace viewer replays. The one screenshot that matters is taken on failure.
        await context.Tracing.StartAsync(new TracingStartOptions { Snapshots = true, Screenshots = false, Title = name });
        var page = await context.NewPageAsync();
        return new Journey(suite, name, context, page);
    }

    /// <summary>
    ///     Runs one step. A step that throws ends the journey there: its failure names the step and where the
    ///     trace was kept, and the steps after it do not run. One that never ends fails too, long before its run would be cut.
    /// </summary>
    public Task StepAsync(string step, Func<Task> body) => StepAsync(step, body, HangCeiling);

    /// <summary><see cref="StepAsync(string, Func{Task})" />, calling it a hang after <paramref name="ceiling" />.</summary>
    public async Task StepAsync(string step, Func<Task> body, TimeSpan ceiling)
    {
        ArgumentNullException.ThrowIfNull(body);
        if (_failed)
        {
            throw new InvalidOperationException($"{_name}: a step already failed; \"{step}\" was not run.");
        }

        _step++;
        try
        {
            var running = body();
            if (await Task.WhenAny(running, Task.Delay(ceiling)) != running)
            {
                throw new TimeoutException($"The step was still waiting after {ceiling}: for something the page never did.");
            }

            await running;
        }
        catch (Exception error)
        {
            _failed = true;
            var kept = await KeepAsync(step);
            throw new JourneyStepFailedException(
                $"{_name} failed at step {_step}, \"{step}\"; the steps after it did not run. Trace, screenshot, HTML and console: {kept}",
                error);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (!_failed)
        {
            // A green journey keeps nothing: stopping without a path discards the trace.
            await StopTracingAsync(path: null);
        }

        await Context.CloseAsync();
    }

    private void Record(string line)
    {
        lock (_console)
        {
            _console.Add(line);
        }
    }

    private async Task<string> KeepAsync(string step)
    {
        var dir = ArtifactsFor(_suite, _name);
        await File.WriteAllTextAsync(
            Path.Combine(dir, "step.txt"), $"step {_step}: {step}\n");
        await File.WriteAllLinesAsync(Path.Combine(dir, "console.txt"), Console);
        await BestEffortAsync(() => Page.ScreenshotAsync(new PageScreenshotOptions
        {
            Path = Path.Combine(dir, "page.png"),
            FullPage = true,
        }));
        await BestEffortAsync(async () => await File.WriteAllTextAsync(Path.Combine(dir, "page.html"), await Page.ContentAsync()));
        await StopTracingAsync(Path.Combine(dir, "trace.zip"));
        return dir;
    }

    private Task StopTracingAsync(string? path) =>
        BestEffortAsync(() => Context.Tracing.StopAsync(new TracingStopOptions { Path = path }));

    // The page may already be closed or crashed by the failure being reported; what could be kept is kept, and
    // the step's own error is what the run reports.
    private static async Task BestEffortAsync(Func<Task> keep)
    {
        try
        {
            await keep().WaitAsync(TimeSpan.FromSeconds(30));
        }
        catch (TimeoutException)
        {
        }
        catch (PlaywrightException)
        {
        }
        catch (IOException)
        {
        }
    }

    /// <summary>Where a failing journey's artifacts are written: <c>TestResults/E2E/&lt;suite&gt;/&lt;journey&gt;</c> at the repository root.</summary>
    public static string ArtifactsFor(string suite, string journey)
    {
        static string Safe(string name) =>
            string.Concat(name.Select(c => char.IsLetterOrDigit(c) || c is '_' or '-' or '.' ? c : '_'));

        var dir = Path.Combine(RepositoryRoot(), "TestResults", "E2E", Safe(suite), Safe(journey));
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static string RepositoryRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Rask.slnx")))
            {
                return dir.FullName;
            }
        }

        return AppContext.BaseDirectory;
    }
}

/// <summary>A journey step failed; the message names the step and where its trace was kept.</summary>
public sealed class JourneyStepFailedException(string message, Exception inner) : Exception(message, inner);
