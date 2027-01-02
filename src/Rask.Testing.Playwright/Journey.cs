using Microsoft.Playwright;

namespace Rask.Testing;

/// <summary>
///     One flow a person takes through the app, as named steps run in order that stop at the first one that fails:
///     <c>await using var journey = await site.Journey("Orders", site.Admin);</c>, then
///     <c>await journey.Step("places an order", async () => { … });</c>.
/// </summary>
/// <remarks>
///     <para>
///         A browser context of its own (its own cookies and storage) and one <see cref="Page" />; another tab is
///         <see cref="Tab" />, and a page opened elsewhere joins with <see cref="Watch" />. A page error or an answer of
///         400 or worse on any of them fails the step it happens in — not once at the end — unless the step tolerates it.
///     </para>
///     <para>
///         A trace of every page is recorded throughout and kept ONLY when a step fails, with each page's screenshot and
///         HTML and what the pages wrote to their consoles, under <c>TestResults/E2E/&lt;journey&gt;</c> at the
///         repository's root — the folder a CI job keeps from a red run. A green journey writes nothing.
///     </para>
///     <para>
///         A page booting or a live connection opening costs seconds, so a journey pays it once for a whole flow: each
///         journey is a test class (<c>OrdersJourneyTests</c>) of one <c>[Fact]</c>, which xUnit runs beside the others.
///     </para>
/// </remarks>
public sealed class Journey : IAsyncDisposable
{
    private readonly string _name;
    private readonly List<IPage> _pages = [];
    private readonly List<IBrowserContext> _traced = [];
    private readonly List<string> _problems = [];
    private readonly List<string> _console = [];
    private int _step;
    private bool _failed;

    private Journey(string name, IBrowserContext context, IPage page)
    {
        _name = name;
        Context = context;
        Page = page;
    }

    /// <summary>The journey's own browser context.</summary>
    public IBrowserContext Context { get; }

    /// <summary>The journey's page, opened in <see cref="Context" />.</summary>
    public IPage Page { get; }

    /// <summary>Every page error and every answer of 400 or worse the journey's pages met so far, tolerated ones too.</summary>
    public IReadOnlyList<string> Problems => Copy(_problems);

    /// <summary>What the journey's pages wrote to their consoles so far.</summary>
    public IReadOnlyList<string> Console => Copy(_console);

    /// <summary>
    ///     Opens a journey named <paramref name="name" /> in <paramref name="context" /> — one the site opened, signed in
    ///     or not: tracing, and one page. <c>site.Journey(name)</c> opens the context too.
    /// </summary>
    /// <param name="context">The journey's browser context: <c>await site.Context(state)</c>.</param>
    /// <param name="name">The journey's name: its test class's, which names the folder a failure is kept in.</param>
    /// <returns>The journey, its page blank.</returns>
    public static async Task<Journey> Start(IBrowserContext context, string name)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var journey = new Journey(name, context, await context.NewPageAsync().ConfigureAwait(false));
        await journey.Watch(journey.Page).ConfigureAwait(false);
        return journey;
    }

    /// <summary>Another page of the journey's context — a second tab — watched as the first is.</summary>
    /// <returns>The new page, blank.</returns>
    public async Task<IPage> Tab() => await Watch(await Context.NewPageAsync().ConfigureAwait(false)).ConfigureAwait(false);

    /// <summary>
    ///     Watches <paramref name="page" />, a page opened outside the journey (another person's), as the journey's own:
    ///     its errors and failed answers count against the step that meets them, and its context is traced from here on.
    /// </summary>
    /// <param name="page">The page.</param>
    /// <returns>The same page: <c>var other = await journey.Watch(await site.SignedIn("ann"));</c>.</returns>
    public async Task<IPage> Watch(IPage page)
    {
        ArgumentNullException.ThrowIfNull(page);
        page.Console += (_, message) => Record(_console, $"[{message.Type}] {message.Text}");
        page.PageError += (_, error) =>
        {
            Record(_console, $"[pageerror] {error}");
            Record(_problems, $"page error: {error}");
        };
        page.Response += (_, response) =>
        {
            if (response.Status >= 400)
            {
                Record(_problems, $"{response.Status} {response.Url}");
            }
        };
        bool trace;
        lock (_pages)
        {
            _pages.Add(page);
            trace = !_traced.Contains(page.Context);
            if (trace)
            {
                _traced.Add(page.Context);
            }
        }

        if (trace)
        {
            // DOM snapshots, not a screenshot per action: journeys share a runner's cores, and the snapshots are what the
            // trace viewer replays. The screenshots that matter are taken on failure.
            await page.Context.Tracing.StartAsync(new() { Snapshots = true, Screenshots = false, Title = _name }).ConfigureAwait(false);
        }

        return page;
    }

    /// <summary>
    ///     Runs one step. A step that throws, or in which a page meets an error or an answer of 400 or worse, ends the
    ///     journey there: the failure names the step and the folder its trace was kept in, and no later step runs.
    /// </summary>
    /// <param name="step">What the step does, as the failure will say it: <c>"places an order"</c>.</param>
    /// <param name="body">The step.</param>
    /// <returns>A task that completes once the step passed.</returns>
    /// <exception cref="JourneyException">The step failed.</exception>
    public Task Step(string step, Func<Task> body) => Step(step, body, static _ => false);

    /// <summary>
    ///     Runs one step that expects some failed answers: <paramref name="tolerated" /> says which problems — <c>"404 …"</c>,
    ///     <c>"page error: …"</c> — do not fail it.
    /// </summary>
    /// <param name="step">What the step does.</param>
    /// <param name="body">The step.</param>
    /// <param name="tolerated">Whether a problem the step meets is one it expects.</param>
    /// <returns>A task that completes once the step passed.</returns>
    /// <exception cref="JourneyException">The step failed.</exception>
    public async Task Step(string step, Func<Task> body, Func<string, bool> tolerated)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(step);
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(tolerated);
        if (_failed)
        {
            throw new InvalidOperationException($"{_name}: a step already failed; \"{step}\" was not run.");
        }

        _step++;
        var before = Copy(_problems).Count;
        try
        {
            await body().ConfigureAwait(false);
        }
        catch (Exception error)
        {
            throw await Failed(step, Met(before, tolerated), error).ConfigureAwait(false);
        }

        if (Met(before, tolerated) is { Count: > 0 } met)
        {
            throw await Failed(step, met, null).ConfigureAwait(false);
        }
    }

    /// <summary>Stops tracing — keeping nothing, once every step passed — and closes the journey's context.</summary>
    /// <returns>A task that completes once the context is closed.</returns>
    public async ValueTask DisposeAsync()
    {
        if (!_failed)
        {
            // stopped without a path, a trace is thrown away
            foreach (var context in Copy(_traced))
            {
                await JourneyArtifacts.BestEffort(() => context.Tracing.StopAsync(new())).ConfigureAwait(false);
            }
        }

        await JourneyArtifacts.BestEffort(() => Context.CloseAsync()).ConfigureAwait(false);
    }

    private List<string> Met(int before, Func<string, bool> tolerated) =>
        [.. Copy(_problems).Skip(before).Where(problem => !tolerated(problem))];

    private async Task<JourneyException> Failed(string step, List<string> met, Exception? error)
    {
        _failed = true;
        var folder = await JourneyArtifacts.Keep(_name, $"step {_step}: {step}", met, Copy(_console), Copy(_pages), Copy(_traced))
            .ConfigureAwait(false);
        var said = met.Count == 0 ? "" : $" The pages met: {string.Join("; ", met)}.";
        var message = $"{_name} failed at step {_step}, \"{step}\"; the steps after it did not run.{said} "
                      + $"Trace, screenshots, HTML and console: {folder}";
        return error is null ? new JourneyException(message, step, met) : new JourneyException(message, step, met, error);
    }

    private static void Record(List<string> lines, string line)
    {
        lock (lines)
        {
            lines.Add(line);
        }
    }

    private static List<T> Copy<T>(List<T> items)
    {
        lock (items)
        {
            return [.. items];
        }
    }
}
