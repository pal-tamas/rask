using System.Diagnostics;
using System.Security.Cryptography;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;

namespace Rask.Testing;

/// <summary>
///     Your app, running for tests in a real browser, with a database of its own. For what only a browser shows: styles, focus and keys,
///     a live connection that breaks, a phone's width.
/// </summary>
/// <remarks>
///     <para>
///         The app is the build your test project references; it starts when the first test needs it and is removed at the end. The browser
///         is fetched once. Every test has a page of its own, and <c>site.SignedIn("ann")</c> hands one with her signed in.
///     </para>
///     <para>
///         <c>site.Walk(path)</c> opens a page and fails on whatever is wrong with it: an error in the console, a request that failed, a
///         connection that closed, something wider than a phone. That one test over all pages finds most of what breaks.
///     </para>
///     <para><b>A flow</b></para>
///     <para>
///         A journey is what one person does, in named steps on one page. It stops at the first that fails and keeps a picture, the
///         page and a trace of it under <c>TestResults/E2E</c>. Write one for each thing the app must never lose, not one for each page.
///     </para>
///     <code lang="cs">
/// await using var journey = await site.Journey("Orders", site.Admin);
/// var page = journey.Page;
///
/// await journey.Step("adds a product", async () =>
/// {
///     await page.GotoAsync(Routes.ProductCreate());
///     await page.Fill(("Name", "Tea"), ("Price", "3.50"));
///     await page.Submit();
///     await Controls.Said(page, "Tea saved.");
/// });
///     </code>
///     <para>
///         What a journey needs to be there is written in the site's <c>Arrange</c>, through the aggregates' own methods.
///     </para>
///     <para><b>The common mistake</b></para>
///     <para>
///         Looking at the page right after <c>ClickAsync</c>. The click is over before the app has answered: <c>await page.WaitForRask()</c>
///         waits until the answer is drawn. The calls of a journey do it themselves.
///     </para>
/// </remarks>
/// <example>
///     <code lang="cs">
/// using Rask.Testing;
///
/// [assembly: AssemblyFixture(typeof(RaskSite&lt;Program&gt;))]
///
/// public sealed class EveryPageTests(RaskSite&lt;Program&gt; site)
/// {
///     public static TheoryData&lt;string&gt; Pages() => [.. RaskSite.Pages&lt;Program&gt;().Without("/logout")];
///
///     [Theory]
///     [MemberData(nameof(Pages))]
///     public Task Every_page_opens_whole(string path) => site.Walk(path).As(site.Admin);
/// }
///     </code>
/// </example>
/// <page address="testing-e2e" description="Run your C# web app in a real browser with Playwright: walk every page, sign in once, and write a journey for each flow the app must never lose." title="Testing in a real browser" group="Testing" order="5" steps="none" members="RaskSite Journey" search="Playwright tests of a C# web app, with journeys" />
public partial class RaskSite : IAsyncDisposable
{
    private const int PhoneHeight = 844;

    // Run in the page at phone width once it has settled, after two frames so a layout the resize set off is in. Names the
    // element reaching furthest right, which is the one to fix far more often than the page.
    private const string Overflow = """
        () => new Promise(done => requestAnimationFrame(() => requestAnimationFrame(() => {
            const root = document.documentElement;
            const width = root.clientWidth;
            if (root.scrollWidth <= width) return done(null);
            let widest = null, right = width;
            for (const element of document.body.querySelectorAll('*')) {
                const box = element.getBoundingClientRect();
                if (box.right > right + 0.5) { right = box.right; widest = element; }
            }
            const name = widest === null ? 'the page' : widest.tagName.toLowerCase()
                + (widest.id ? '#' + widest.id : '')
                + [...widest.classList].slice(0, 3).map(c => '.' + c).join('');
            done('wider than a phone: ' + root.scrollWidth + ' px across ' + width + ' px, widest is ' + name
                + ' (' + Math.round(right) + ' px)');
        })))
        """;

    private readonly AppBuild _build;
    private readonly string _firstRunToken = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));
    private readonly Lazy<Task> _started;
    private readonly Lazy<Task<(IPlaywright Playwright, IBrowser Browser)>> _browser;
    // Each name's shared sign-in: its storage state, and what the app answered it when it was new (SignInProbe).
    private readonly Dictionary<string, (string State, string Answer)> _signedIn = new(StringComparer.Ordinal);
    private readonly SemaphoreSlim _signingIn = new(1, 1);
    private readonly TestContexts _perTest = new(TestScope.Current);
    private HostProcess? _host;
    private Uri? _address;

    /// <summary>
    ///     The app built (or published) at <paramref name="host" />, run from that folder — for an app the test project
    ///     does not reference. Set the site up before it starts, in an object initializer or a derived class's constructor.
    /// </summary>
    /// <param name="host">The app's <c>App.dll</c>.</param>
    public RaskSite(string host) : this(AppBuild.At(host))
    {
    }

    private protected RaskSite(AppBuild build)
    {
        _build = build;
        ContentRoot = build.ContentRoot;
        Folder = Directory.CreateTempSubdirectory("rask-site-").FullName;
        Password = "walk-" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(12));
        Environment = new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            ["ASPNETCORE_ENVIRONMENT"] = "Testing",
            ["Rask__Mail__PickupDirectory"] = Path.Combine(Folder, "mail"),
            ["Rask__Auth__FirstRunToken"] = _firstRunToken,
        };
        _started = new Lazy<Task>(() => Task.Run(Starting));
        _browser = new Lazy<Task<(IPlaywright, IBrowser)>>(() => Task.Run(Launching));
        _settings = new Lazy<ServiceProvider>(HostSettings);
    }

    /// <summary>The app's built assembly, which <c>dotnet</c> runs.</summary>
    public string Host => _build.Host;

    /// <summary>The folder the app runs in — its <c>appsettings.json</c> and <c>wwwroot</c>: the app's project folder for a build.</summary>
    public string ContentRoot { get; set; }

    /// <summary>
    ///     The app's environment variables, over this process's own. A <c>null</c> value removes one. ASP.NET reads
    ///     <c>Rask__Section__Key</c> as the setting <c>Rask:Section:Key</c>. A connection string named here, or in this
    ///     process's own environment, is the app's: the SQLite file in <see cref="Folder" /> is only for one named nowhere.
    /// </summary>
    public IDictionary<string, string?> Environment { get; }

    /// <summary>
    ///     A file the app's output is appended to as it writes it, line by line, so what it said survives a run cut
    ///     short; <c>null</c>, the default, for none. <see cref="Log" /> and <see cref="Said" /> answer either way.
    /// </summary>
    public string? HostLog { get; set; }

    /// <summary>The path the site waits on until it answers with a success status. A <c>RaskApp</c> answers at <c>/health</c>.</summary>
    public string Health { get; set; } = "/health";

    /// <summary>How long the app may take to answer <see cref="Health" />: three minutes, for a cold start on a busy machine.</summary>
    public TimeSpan StartWithin { get; set; } = TimeSpan.FromMinutes(3);

    /// <summary>
    ///     The administrator's name. Signing in through Rask.Auth (no <see cref="SignIn" /> of the app's own) — its API, or
    ///     the <c>/login</c> and <c>/register</c> pages <c>rask new</c> writes — the site registers this account first, with
    ///     the app's one-time token, so it is the account that claims the app.
    /// </summary>
    public string Admin { get; set; } = "admin@example.com";

    /// <summary>The password every account the site signs in with uses: a new one each run, unless the app's test data says otherwise.</summary>
    public string Password { get; set; }

    /// <summary>
    ///     How the app signs a person in, for an app that signs in neither through Rask.Auth's API nor through the pages
    ///     <c>rask new</c> writes: the page is blank, and the sign-in is done once it returns. <c>site.SignIn = async (page, name) => { await page.GotoAsync("/login"); … };</c>
    /// </summary>
    public Func<IPage, string, Task>? SignIn { get; set; }

    /// <summary>
    ///     What every browser context the site opens starts from — the viewport, the locale, the time zone:
    ///     <c>site.Contexts.Locale = "hu-HU";</c>
    /// </summary>
    public BrowserNewContextOptions Contexts { get; } = new();

    /// <summary>
    ///     Where the app sends a visitor to sign in: <c>/login</c>, as Rask.Auth does. A walk signed in that lands there
    ///     fails — the sign-in did not hold.
    /// </summary>
    public string SignInPage { get; set; } = "/login";

    /// <summary>
    ///     How long every wait of a test may take before it fails: a page's load, a click's actionability, <c>Settled</c>,
    ///     <c>Rows</c>, <c>Submit</c>, <c>Said</c>, a locator's <c>WaitFor</c> — one setting, so no call carries a timeout of
    ///     its own. One minute, for a busy CI machine. Read when a browser context opens: set it before the first page.
    /// </summary>
    public TimeSpan Patience { get; set; } = TimeSpan.FromMinutes(1);

    /// <summary>The width a walk checks the page fits, in CSS pixels: 390, a phone held upright.</summary>
    public int PhoneWidth { get; set; } = 390;

    /// <summary>The run's own folder: the app's database files and mail. Deleted with the site.</summary>
    public string Folder { get; }

    /// <summary>Where the app listens, <c>http://localhost:{port}/</c>. Every page the site opens resolves a relative URL against it.</summary>
    /// <exception cref="InvalidOperationException">The app has not started yet.</exception>
    public Uri Address => _address ?? throw new InvalidOperationException(
        "The site has not started yet: await site.Start() first — or site.Walk(…), site.SignedIn(…) or site.SignedOut(), which start it.");

    /// <summary>Everything the app has written so far, standard output and error together.</summary>
    public string Log => _host?.Output ?? "";

    /// <summary>The pages of the app <typeparamref name="TProgram" /> is in, for a test that walks every one.</summary>
    /// <typeparam name="TProgram">A type in the app — its <c>Program</c>.</typeparam>
    /// <returns>Every page its route table opens without a value, in path order.</returns>
    public static SitePages Pages<TProgram>() where TProgram : class => SitePages.Of(typeof(TProgram).Assembly);

    /// <summary>Whether the app has written <paramref name="text" /> since it started — a warning it should have given.</summary>
    /// <param name="text">The text to look for, as written.</param>
    /// <returns><c>true</c> when a line holds it.</returns>
    public bool Said(string text) => _host?.Said(text) ?? false;

    /// <summary>
    ///     Starts the app, once, waits until it answers <see cref="Health" />, and runs <see cref="Arrange" />. Every page the
    ///     site opens calls it.
    /// </summary>
    /// <returns>A task that completes once the app answers.</returns>
    /// <exception cref="InvalidOperationException">The app stopped as it started; the message holds what it said.</exception>
    /// <exception cref="TimeoutException">It did not answer within <see cref="StartWithin" />.</exception>
    public Task Start() => _started.Value;

    /// <summary>A new page, signed out, in a browser context of its own.</summary>
    /// <remarks>Its context is closed once the test is over.</remarks>
    /// <returns>The page, still blank: <c>await page.GotoAsync("/orders")</c>.</returns>
    public async Task<IPage> SignedOut()
    {
        var context = await Context().ConfigureAwait(false);
        return await context.NewPageAsync().ConfigureAwait(false);
    }

    /// <summary>
    ///     A new page signed in as <paramref name="name" />, in a browser context of its own. The first one signs in; every
    ///     later one starts from that sign-in's cookies — once the app still answers them as signed in: a sign-in a test
    ///     ended (signed out, its session gone) is replaced by a new one, so no test can sign the others out.
    /// </summary>
    /// <remarks>Its context is closed once the test is over.</remarks>
    /// <param name="name">Who: an account's name, or <see cref="Admin" />.</param>
    /// <param name="fresh">
    ///     <c>true</c> signs in anew, a sign-in of this page's own — for a test that signs them out, or signs them in
    ///     somewhere else. The shared sign-in the other pages start from is left as it is.
    /// </param>
    /// <returns>The page, still blank: <c>await page.GotoAsync("/orders")</c>.</returns>
    public async Task<IPage> SignedIn(string name, bool fresh = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var state = await StateOf(name, fresh).ConfigureAwait(false);
        var context = await Context(state).ConfigureAwait(false);
        return await context.NewPageAsync().ConfigureAwait(false);
    }

    /// <summary>
    ///     A new browser context on the app, started from <see cref="Contexts" />, every relative URL resolved against
    ///     <see cref="Address" /> — for a test that opens its pages itself. Starts the app first.
    /// </summary>
    /// <remarks>Closed once the test is over.</remarks>
    /// <param name="storageState">
    ///     The cookies and storage it starts from, as Playwright's <c>StorageStateAsync()</c> writes them; <c>null</c> for
    ///     none, signed out.
    /// </param>
    /// <returns>The context, with no page yet: <c>await context.NewPageAsync()</c>.</returns>
    public async Task<IBrowserContext> Context(string? storageState = null)
    {
        await Start().ConfigureAwait(false);
        var (_, browser) = await _browser.Value.ConfigureAwait(false);
        await _perTest.CloseFinished().ConfigureAwait(false);
        var context = await browser.NewContextAsync(new BrowserNewContextOptions(Contexts)
        {
            BaseURL = Address.ToString(),
            StorageState = storageState,
        }).ConfigureAwait(false);
        context.SetDefaultTimeout((float)Patience.TotalMilliseconds);
        context.SetDefaultNavigationTimeout((float)Patience.TotalMilliseconds);
        context.Close += (_, _) => _perTest.Closed(context);
        _perTest.Opened(context, () => Closing(context));
        return context;
    }

    /// <summary>
    ///     Opens <paramref name="path" /> and fails on anything wrong with it: an answer that is not a success (the
    ///     not-found page, the forbidden one), a console or page error, a request to the app that failed or answered 400 or
    ///     worse, a connection opened twice or closed, the error overlay, and a page wider than <see cref="PhoneWidth" />.
    /// </summary>
    /// <param name="path">The page, from the app's root: <c>"/orders"</c>.</param>
    /// <returns>The walk, run when awaited — signed out, or <c>.As(name)</c>.</returns>
    public PageWalk Walk(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return new PageWalk(user => Walking(path, user), null);
    }

    /// <summary>
    ///     Watches <paramref name="page" /> from now on for a console error, an error it throws, and a request to the app that
    ///     failed or answered 400 or worse.
    /// </summary>
    /// <param name="page">A page the site opened.</param>
    /// <returns>What it has seen so far, growing as the page goes on.</returns>
    public PageProblems Watch(IPage page)
    {
        ArgumentNullException.ThrowIfNull(page);
        var problems = new PageProblems();
        page.Console += (_, message) =>
        {
            // Chromium's own line for a failed load names no address; the response below names it, so it is said once.
            if (string.Equals(message.Type, "error", StringComparison.Ordinal)
                && !message.Text.StartsWith("Failed to load resource:", StringComparison.Ordinal))
            {
                problems.Add($"console error: {message.Text}");
            }
        };
        page.PageError += (_, error) => problems.Add($"page error: {error}");
        page.RequestFailed += (_, request) =>
        {
            if (IsTheApps(request.Url))
            {
                problems.Add($"{request.Method} {PathOf(request.Url)} failed: {request.Failure}");
            }
        };
        page.Response += (_, response) =>
        {
            if (response.Status >= 400 && IsTheApps(response.Url))
            {
                problems.Add($"{response.Request.Method} {PathOf(response.Url)} answered {response.Status} {response.StatusText}");
            }
        };
        return problems;
    }

    /// <summary>Ends the app and every process it started, closes the browser, and deletes <see cref="Folder" />.</summary>
    /// <remarks>
    ///     A site that keeps stand-ins of its own disposes them with it:
    ///     <c>public override async ValueTask DisposeAsync() { await _mail.DisposeAsync(); await base.DisposeAsync(); }</c>
    /// </remarks>
    /// <returns>A task that completes once all of it is gone.</returns>
    public virtual async ValueTask DisposeAsync()
    {
        await Closing().ConfigureAwait(false);
        GC.SuppressFinalize(this);
    }

    private async Task Closing()
    {
        if (_browser.IsValueCreated && _browser.Value.IsCompletedSuccessfully)
        {
            var (playwright, browser) = await _browser.Value.ConfigureAwait(false);
            await browser.CloseAsync().ConfigureAwait(false);
            playwright.Dispose();
        }

        if (_host is { } host)
        {
            await host.DisposeAsync().ConfigureAwait(false);
        }

        _signingIn.Dispose();
        await LetGoOfTheDatabase().ConfigureAwait(false);
        try
        {
            Directory.Delete(Folder, recursive: true);
        }
        catch (IOException)
        {
            // a file the OS still holds: the temp folder's own cleanup takes it
        }
    }

    private async Task Starting()
    {
        if (!File.Exists(Host))
        {
            throw new InvalidOperationException(
                $"The app's build is not there: {Host}. Build the app first — a test project that references it builds it "
                + "with the tests.");
        }

        const int attempts = 5;
        for (var attempt = 1; attempt <= attempts; attempt++)
        {
            var address = new Uri($"http://localhost:{LoopbackPort.Reserve()}/");
            var host = HostProcess.Start(StartInfo(address), HostLog);
            if (await host.Answering(new Uri(address, Health), StartWithin).ConfigureAwait(false))
            {
                _host = host;
                _address = address;
                await Arrange().ConfigureAwait(false);
                return;
            }

            await host.DisposeAsync().ConfigureAwait(false);
        }

        throw new InvalidOperationException(
            $"The app could not listen: {attempts} free ports in a row were taken before it could bind them. "
            + "Something on this machine takes ports as fast as they are handed out.");
    }

    internal ProcessStartInfo StartInfo(Uri address)
    {
        // The dotnet the test run is on, when the SDK says which; the one on the PATH otherwise.
        var dotnet = System.Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") is { Length: > 0 } path && File.Exists(path)
            ? path
            : "dotnet";
        var start = new ProcessStartInfo(dotnet) { WorkingDirectory = ContentRoot };
        start.ArgumentList.Add(Host);

        // The run's own SQLite files, for a store the app is given no database for: named in Environment (null too,
        // which removes it) or in the environment it inherits from this process.
        foreach (var (key, file) in (ReadOnlySpan<(string, string)>)[("Rask__ConnectionStrings__App", "app.db"), ("Rask__ConnectionStrings__Logs", "logs.db")])
        {
            if (!Environment.ContainsKey(key) && !start.Environment.ContainsKey(key))
            {
                start.Environment[key] = $"Data Source={Path.Combine(Folder, file)}";
            }
        }

        start.Environment[Rask.Core.HandlerRecord.Variable] = Rask.Core.HandlerRecord.ForHost();
        foreach (var (key, value) in Environment)
        {
            if (value is null)
            {
                start.Environment.Remove(key);
            }
            else
            {
                start.Environment[key] = value;
            }
        }

        start.Environment["ASPNETCORE_URLS"] = address.GetLeftPart(UriPartial.Authority);
        return start;
    }

    private static async Task<(IPlaywright, IBrowser)> Launching()
    {
        // Installs Chromium the first time on a machine; a no-op once it is there.
        var installed = Microsoft.Playwright.Program.Main(["install", "chromium"]);
        if (installed != 0)
        {
            throw new InvalidOperationException($"playwright install chromium exited with code {installed}.");
        }

        var playwright = await Playwright.CreateAsync().ConfigureAwait(false);
        var browser = await playwright.Chromium.LaunchAsync().ConfigureAwait(false);
        return (playwright, browser);
    }

    // A context the test closed itself, or the browser with it, is gone already: nothing is left to close.
    private static async Task Closing(IBrowserContext context)
    {
        try
        {
            await context.CloseAsync().ConfigureAwait(false);
        }
        catch (PlaywrightException)
        {
            // closed already, with its browser
        }
    }

    private async Task<string> StateOf(string name, bool fresh)
    {
        await _signingIn.WaitAsync().ConfigureAwait(false);
        try
        {
            return await SignedInState(name, fresh).ConfigureAwait(false);
        }
        finally
        {
            _signingIn.Release();
        }
    }

    // Under _signingIn. The administrator claims the app before anyone else registers through Rask.Auth. A fresh sign-in
    // is the page's own and never the shared one, so signing it out leaves the others signed in; the shared one is asked
    // whether it still holds before it is handed out, and signed in again when a test ended it some other way.
    private async Task<string> SignedInState(string name, bool fresh)
    {
        if (!fresh && _signedIn.TryGetValue(name, out var known)
            && string.Equals(await AnswerTo(known.State).ConfigureAwait(false), known.Answer, StringComparison.Ordinal))
        {
            return known.State;
        }

        if (SignIn is null && !string.Equals(name, Admin, StringComparison.Ordinal))
        {
            await SignedInState(Admin, fresh: false).ConfigureAwait(false);
        }

        var state = await SigningIn(name).ConfigureAwait(false);
        if (!fresh)
        {
            _signedIn[name] = (state, await AnswerTo(state).ConfigureAwait(false));
        }

        return state;
    }

    private async Task<string> AnswerTo(string state)
    {
        var (playwright, _) = await _browser.Value.ConfigureAwait(false);
        return await SignInProbe.Answer(playwright.APIRequest, Address, state, SignInPage).ConfigureAwait(false);
    }

    private async Task<string> SigningIn(string name)
    {

        var context = await Context().ConfigureAwait(false);
        try
        {
            var page = await context.NewPageAsync().ConfigureAwait(false);
            if (SignIn is { } signIn)
            {
                await signIn(page, name).ConfigureAwait(false);
            }
            else
            {
                try
                {
                    await RaskAuthSignIn.SignIn(page, Health, name, Password, _firstRunToken).ConfigureAwait(false);
                }
                catch (InvalidOperationException failed)
                {
                    throw new InvalidOperationException(
                        $"{failed.Message}{System.Environment.NewLine}The app said, last:{System.Environment.NewLine}{LastSaid()}", failed);
                }
            }

            return await context.StorageStateAsync().ConfigureAwait(false);
        }
        finally
        {
            await context.CloseAsync().ConfigureAwait(false);
        }
    }

    private async Task Walking(string path, string? user)
    {
        var page = user is null ? await SignedOut().ConfigureAwait(false) : await SignedIn(user).ConfigureAwait(false);
        try
        {
            var problems = Watch(page);
            var connections = 0;
            page.WebSocket += (_, socket) =>
            {
                if (IsTheApps(socket.Url))
                {
                    Interlocked.Increment(ref connections);
                    socket.Close += (_, _) => problems.Add("the connection to the app closed");
                }
            };

            await page.GotoAsync(path).ConfigureAwait(false);
            await page.WaitForRask().ConfigureAwait(false);
            if (user is not null && new Uri(page.Url).AbsolutePath.StartsWith(SignInPage, StringComparison.Ordinal)
                && !path.StartsWith(SignInPage, StringComparison.Ordinal))
            {
                problems.Add($"{user} was sent to sign in ({PathOf(page.Url)}): the sign-in did not hold");
            }

            if (await page.Locator(".rask-overlay[data-show]").CountAsync().ConfigureAwait(false) > 0)
            {
                problems.Add("the error overlay is showing");
            }

            if (Volatile.Read(ref connections) > 1)
            {
                problems.Add($"the connection to the app was opened {connections} times");
            }

            await page.SetViewportSizeAsync(PhoneWidth, PhoneHeight).ConfigureAwait(false);
            if (await page.EvaluateAsync<string?>(Overflow).ConfigureAwait(false) is { } wide)
            {
                problems.Add(wide);
            }

            problems.Close();
            if (problems.Count > 0)
            {
                throw new WalkException(path, user, [.. problems], LastSaid());
            }
        }
        finally
        {
            await page.Context.CloseAsync().ConfigureAwait(false);
        }
    }

    // The end of what the app wrote: where the reason for a failure is, without the whole run's log.
    private string LastSaid() => string.Join(System.Environment.NewLine, Log.ReplaceLineEndings("\n").Split('\n').TakeLast(40));

    private bool IsTheApps(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri)
        && string.Equals(uri.Authority, Address.Authority, StringComparison.OrdinalIgnoreCase);

    private static string PathOf(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.PathAndQuery : url;
}
