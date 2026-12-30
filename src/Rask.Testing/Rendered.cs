using System.Diagnostics;
using System.Text.Json;
using Rask.Core;
using Rask.Core.Live;
using Rask.Core.Routing;

namespace Rask.Testing;

/// <summary>
///     A page under test, used as a person uses it: type into the field that says "Name", press the button that says "Save", see
///     "Saved".
/// </summary>
/// <remarks>
///     <para>
///         <c>Visit</c> starts your app inside the test, with its own services and settings and a new database, and goes to the address
///         through the real router. What the test itself reads, such as <c>Product.Count()</c>, is that database. A field is found by its
///         label, so the test fails when a reader would be lost, and not when the markup moves.
///     </para>
///     <para>
///         Nobody is signed in until <c>.As(user)</c> says who. A page that needs somebody then sends the visit to <c>/login</c>, as in the
///         app.
///     </para>
///     <para><b>What leaves the page</b></para>
///     <para>
///         Mails, jobs and events are recorded in place of being sent, once the test asks for it. <c>Run()</c> does what was recorded, one
///         stage at a time.
///     </para>
///     <code lang="cs">
/// using var outbox = Outbox.Fake();
/// using var mail = Mail.Fake();
///
/// await page.Click("Place order");
/// await outbox.Run();
///
/// mail.Sent().To("ann@example.com").Once();
///     </code>
///     <para>
///         Likewise <c>Jobs.Fake()</c>, <c>Cache.Fake()</c>, <c>Files.Fake()</c> and <c>Push.Fake()</c>. <c>Clock.Fake(at: …)</c> stops the
///         clock, and <c>Advance</c> moves it. <c>await page.Publish(new OrderPlaced(id))</c> lets the page hear an event.
///     </para>
///     <para><b>The common mistake</b></para>
///     <para>
///         Reading the form's object right after typing. What was typed reaches it with the next press, as in a browser: press Save, then
///         look.
///     </para>
/// </remarks>
/// <example>
///     <code lang="cs">
/// public sealed partial class ProductPageTests : ComponentTest
/// {
///     [Fact]
///     public async Task An_administrator_adds_a_product()
///     {
///         await Accounts.Create&lt;User&gt;("ann@example.com", "a long passphrase", u => u.GrantRole(Role.Admin));
///         var ann = await User.Where(u => u.Email == "ann@example.com").First();
///         var page = Visit("/products/create").As(ann);
///
///         await page.Type("Tea").Into("Name");
///         await page.Click("Add");
///
///         page.Shows("Tea saved.");
///         Assert.Equal(1, await Product.Count());
///     }
///
///     [Fact]
///     public void A_visitor_is_sent_to_sign_in()
///     {
///         var page = Visit("/products/create");
///
///         page.IsAt("/login");
///     }
/// }
///     </code>
/// </example>
/// <page address="testing-pages" title="Testing a page like a person" group="Testing" order="2" steps="none" members="Rendered" search="Test a C# web page by what a reader sees" />
public partial class Rendered : IRenderHandle
{
    private readonly Component _root;
    private readonly IServiceProvider _services;

    // A render walk is single-threaded per session by contract. Here two threads can reach it: the test,
    // and the thread-pool continuation of an asynchronous lifecycle hook signalling through this handle.
    // Serialize them rather than letting a render land mid-walk.
    private readonly Lock _renderLock = new();
    private bool _renderRequested;

    // What hooks asked to navigate to, made between walks (IRenderHandle.TryNavigate).
    private readonly Queue<Action> _navigations = new();

    // A hook that signals on every render would otherwise spin here. A real host has the same hazard and
    // the same answer: drain a bounded number, then let the next explicit render carry on.
    private const int MaxQueuedRenders = 8;

    // Not sealed so Rendered<T> can add Instance; the ctor stays internal, so this type is still
    // only constructible — and only derivable — inside the package.
    internal Rendered(Component root, IServiceProvider services)
    {
        _root = root;
        _services = Navigating.Over(services);

        // Before the first render: LiveRenderContext snapshots the root's handle when it begins, and
        // GetOrCreate/AdoptChild hand that same handle down to the component under test — so it renders
        // through a handle here the way it does under a live session, rather than through none at all.
        _root.RenderHandle = this;
        Html = Render();
    }

    // What the page's controls chose and the model has not been told yet, as a live session holds it.
    private Rask.Core.Forms.PendingBinds? _pendingBinds;

    Rask.Core.Forms.PendingBinds? IRenderHandle.PendingBinds => _pendingBinds ??= new Rask.Core.Forms.PendingBinds(_root);

    /// <summary>The current rendered HTML, reflecting the component's state as of the last render.</summary>
    public string Html { get; private set; }

    // The parsed view of Html, rebuilt lazily and only when the markup actually changed. Keyed on
    // reference rather than value: Render() always produces a fresh string, so a reference match means
    // "this is literally the markup we parsed", with no comparison over a page-sized string.
    private HtmlNode? _parsed;
    private string? _parsedFrom;

    /// <summary>Re-renders the component (e.g. after mutating state it reads) and refreshes <see cref="Html" />.</summary>
    public string Render()
    {
        // The test asks, as a reader or a timer would: not a render the page asked for itself.
        _pace.AskedFromOutside();
        return RenderNow(publishOnly: false);
    }

    // publishOnly: a wave of Settled, which re-fires no OnRendered on a component that has rendered before — as a live
    // session's waves and a server's first response do.
    private string RenderNow(bool publishOnly)
    {
        // The turn before the lock, in this order everywhere: code of the page has its turn as it asks for a render, which
        // takes the lock.
        using var turn = PageTurn.Take(_turn, by: null, "a render");
        lock (_renderLock)
        {
            _renderRequested = false;
            Navigate();
            Html = Walk(publishOnly);

            // Drain renders the walk itself asked for — a lifecycle hook calling StateHasChanged
            // synchronously, which is legal and which a live session answers with one coalesced render
            // once the dispatch unwinds rather than by re-entering the walk in flight.
            for (var i = 0; i < MaxQueuedRenders && _renderRequested; i++)
            {
                _renderRequested = false;
                Navigate();
                Html = Walk(publishOnly);
            }

            _renderRequested = false;
            return Html;
        }
    }

    /// <summary>
    ///     Watches every page's renders the way a live session does: handed the frames of each walk and then its
    ///     markup. Rask's own kit tests set it, to hold every state change they drive to a diff. Unset, a
    ///     render writes no frames at all.
    /// </summary>
    internal static Func<IRenderWatch>? Watching { get; set; }

    private readonly IRenderWatch? _watch = Watching?.Invoke();

    // Every walk collects what it starts — a hook still running, a query's read — into the page's one scope, which
    // Settled waits on. Entered rather than begun: the walk never awaits, and the test's own flow carries no scope after.
    private string Walk(bool publishOnly)
    {
        _pace.WalkStarts();
        using var collecting = QuiescenceScope.Enter(_work);
        if (_watch is null)
        {
            return _root.RenderAsLiveRoot(_services, publishOnly);
        }

        string html;
        using (FrameSinkScope.Push(_watch.Frames()))
        {
            html = _root.RenderAsLiveRoot(_services, publishOnly);
        }

        _watch.Rendered(html);

        return html;
    }

    // How many renders in a row the page has asked for itself, counted as a live session counts them: a control that
    // stops asking after so many (a select handed another question by every render) stops here too.
    private readonly RenderPace _pace = new();

    private readonly PageTurn _turn = new();

    PageTurn? IRenderHandle.Turn => _turn;

    int IRenderHandle.RendersInARow => _pace.Depth;

    void IRenderHandle.AskedAfter(Component by, IHookContext hook) => _pace.AskedAfter(hook.Depth, hook.Polls());

    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(5);

    // The handle the component under test renders through. It records the request rather than rendering
    // on the spot, which is what a live session does too: inside a dispatch every StateHasChanged sets a
    // pending flag and ONE coalesced render runs at the end (LiveSession.RequestRenderInternalAsync's
    // InHandlerScope branch). Rendering inline instead would be wrong twice over — it re-enters a walk
    // already in progress when a hook signals synchronously, and it renders halfway through a multicast
    // event, before the later subscribers of the same event (a Router and its Outlet both listen to
    // RouteState.Changed) have updated the state that render would read.
    // A navigation a hook asked for with no dispatch waiting for it — from a render nothing dispatched, or a hook past
    // its first await. A live session makes it once the walk is over, as a handler would; so does this page.
    bool IRenderHandle.TryNavigate(Action navigate)
    {
        lock (_renderLock)
        {
            _navigations.Enqueue(navigate);
            _renderRequested = true;
        }

        return true;
    }

    private void Navigate()
    {
        while (_navigations.TryDequeue(out var navigate))
        {
            using var handling = ((Navigator)_services.GetService(typeof(Navigator))!).EnterHandler(goesOn: true);
            navigate();
        }
    }

    Task IRenderHandle.RequestRender()
    {
        lock (_renderLock)
        {
            _renderRequested = true;
        }

        return Task.CompletedTask;
    }

    /// <summary>
    ///     The value of the first <c>{name}="..."</c> attribute in the current <see cref="Html" />, or
    ///     <c>null</c> if absent. Action ids live in <c>data-rask-on-{event}</c> attributes.
    /// </summary>
    public string? Attr(string name) => AttributeScan.Attr(Html, name);

    /// <summary>
    ///     The value of every <c>{name}="..."</c> attribute in the current <see cref="Html" />, in document
    ///     order. Empty if none match.
    /// </summary>
    public IReadOnlyList<string> Attrs(string name) => AttributeScan.Attrs(Html, name);

    /// <summary>
    ///     The handler id for the <b>first</b> element wired to <paramref name="domEvent" /> (e.g.
    ///     <c>"click"</c>, <c>"input"</c>, <c>"change"</c>, <c>"submit"</c>), or <c>null</c> if none is
    ///     present. An id belongs to the component that rendered it and survives a re-render, but not
    ///     that element leaving the tree or its component rendering a different set of handlers — so
    ///     treat an id as valid only for the <see cref="Html" /> it was read from and re-query after a
    ///     re-render. When several elements are wired to the same event, use <see cref="HandlerIds" />;
    ///     the event helpers below always target the first match.
    /// </summary>
    public string? HandlerId(string domEvent) => Attr("data-rask-on-" + domEvent);

    /// <summary>
    ///     The handler ids for <b>every</b> element wired to <paramref name="domEvent" />, in document order
    ///     — index the one under test when a component wires several (a grid's sort headers, a list's row
    ///     buttons): <c>await page.Invoke(page.HandlerIds("click")[2])</c>. Like <see cref="HandlerId" />,
    ///     treat these as valid only for the render they were read from, so re-read after every re-render.
    /// </summary>
    public IReadOnlyList<string> HandlerIds(string domEvent) => Attrs("data-rask-on-" + domEvent);

    // ---- structure ----

    /// <summary>
    ///     The single element matching <paramref name="selector" /> in the current render.
    /// </summary>
    /// <remarks>
    ///     Throws when there is no match, and when there is more than one. Both are deliberate: a test that
    ///     silently took the first of several is one that keeps passing after somebody adds a second, and a
    ///     test that silently found nothing is one that asserts about an element that isn't there. The
    ///     message names what was found so the fix is obvious. Use <see cref="FindAll" /> when several
    ///     matches are the point.
    /// </remarks>
    /// <exception cref="ArgumentException"><paramref name="selector" /> is outside the supported subset.</exception>
    /// <exception cref="InvalidOperationException">There is not exactly one match.</exception>
    public HtmlNode Find(string selector)
    {
        var matches = FindAll(selector);
        return matches.Count switch
        {
            1 => matches[0],
            0 => throw new InvalidOperationException(
                $"No element matches '{selector}'.{NearMiss(selector)}\n\n{Html}"),
            _ => throw new InvalidOperationException(
                $"{matches.Count} elements match '{selector}', so Find cannot pick one — use FindAll, or "
                + "narrow the selector:\n  "
                + string.Join("\n  ", matches.Take(10).Select(m => m.Path()))),
        };
    }

    /// <summary>
    ///     Every element matching <paramref name="selector" />, in document order. Empty when none match.
    /// </summary>
    /// <exception cref="ArgumentException"><paramref name="selector" /> is outside the supported subset.</exception>
    public IReadOnlyList<HtmlNode> FindAll(string selector) =>
        HtmlSelector.Select(Root, selector);

    /// <summary>True when at least one element matches <paramref name="selector" />.</summary>
    /// <exception cref="ArgumentException"><paramref name="selector" /> is outside the supported subset.</exception>
    public bool Exists(string selector) => FindAll(selector).Count > 0;

    /// <summary>
    ///     The element carrying <c>data-testid="<paramref name="id" />"</c> — the stable hook to reach for
    ///     when an element has no id of its own and you don't want the test coupled to its classes.
    /// </summary>
    /// <exception cref="InvalidOperationException">There is not exactly one such element.</exception>
    public HtmlNode TestId(string id) => Find($"[data-testid=\"{id}\"]");

    /// <summary>
    ///     The text under the single element matching <paramref name="selector" />, HTML-decoded and with
    ///     runs of whitespace collapsed — what a reader would see, not what the serializer wrote.
    /// </summary>
    /// <exception cref="InvalidOperationException">There is not exactly one match.</exception>
    public string TextOf(string selector) => Normalize(Find(selector).TextContent);

    /// <summary>
    ///     The parsed tree for the current <see cref="Html" />. Reparsed whenever the markup changes, so it
    ///     always reflects the latest render.
    /// </summary>
    public HtmlNode Root
    {
        get
        {
            var html = Html;
            if (!ReferenceEquals(_parsedFrom, html))
            {
                _parsed = HtmlTree.Parse(html);
                _parsedFrom = html;
            }

            return _parsed!;
        }
    }

    // ---- targeting a handler by what it says, not by where it happens to sit ----

    /// <summary>
    ///     The handler id for <paramref name="domEvent" /> on the single element matching
    ///     <paramref name="selector" />.
    /// </summary>
    /// <remarks>
    ///     The reason this exists: <see cref="HandlerId(string)" /> returns the <em>first</em> match in the
    ///     document, and <see cref="HandlerIds(string)" /> is indexed by position — so adding an unrelated
    ///     button above the one under test silently re-points every such assertion at the wrong element,
    ///     and the test keeps passing. Naming the element instead makes the test say what it means.
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    ///     There is not exactly one match, or the matched element is not wired to <paramref name="domEvent" />.
    /// </exception>
    public string HandlerIdFor(string selector, string domEvent)
    {
        var node = Find(selector);
        return node.Attribute("data-rask-on-" + domEvent)
               ?? throw new InvalidOperationException(
                   $"'{node.Path()}' matches '{selector}' but has no {domEvent} handler. Wired here: "
                   + Describe(node.Attributes.Keys
                       .Where(k => k.StartsWith("data-rask-on-", StringComparison.Ordinal))
                       .Select(k => k["data-rask-on-".Length..])));
    }

    /// <summary>
    ///     The events of the single element matching <paramref name="selector" />:
    ///     <c>await page.On("#save").Click()</c>.
    /// </summary>
    /// <remarks>
    ///     A handle rather than <c>Click(selector)</c>: <c>page.Click("Save")</c> already finds a button by the text a
    ///     person reads, and one parameter meaning both would be the trap this API is meant to remove.
    /// </remarks>
    /// <exception cref="InvalidOperationException">There is not exactly one match.</exception>
    public ElementActions On(string selector) => new(this, selector);

    /// <summary>The events of one element, resolved by selector. Obtained from <see cref="On" />.</summary>
    /// <param name="page">The rendered component the element belongs to.</param>
    /// <param name="selector">The selector that names it — re-resolved on each call, so it survives re-renders.</param>
    public readonly struct ElementActions(Rendered page, string selector)
    {
        /// <summary>Dispatches this element's <c>click</c> handler, then re-renders.</summary>
        public Task<string> Click() => Dispatch("click", null);

        /// <summary>Raises <c>input</c> with <paramref name="value" /> as the event's value.</summary>
        public Task<string> Input(string value) => Dispatch("input", JsonValuePayload(value));

        /// <summary>Raises <c>change</c> with <paramref name="value" /> as the event's value.</summary>
        public Task<string> Change(string value) => Dispatch("change", JsonValuePayload(value));

        /// <summary>
        ///     Dispatches this element's <c>submit</c> handler, then re-renders. <paramref name="form" /> is the
        ///     posted form — <c>TestFileBackend.FormPayload(…)</c> for one that carries files.
        /// </summary>
        public Task<string> Submit(string? form = null) => Dispatch("submit", form);

        /// <summary>
        ///     Picks <paramref name="files" /> on this file input: raises its <c>files</c> handler with the
        ///     metadata a real client would send, so the handler receives real <c>IRaskFile</c>s.
        ///     Stage them with <c>TestFileBackend.Add(...)</c> and register that backend — without one the
        ///     handler is handed an empty list and the test silently proves nothing.
        /// </summary>
        public Task<string> Files(params TestFile[] files) =>
            Dispatch("files", TestFileBackend.PayloadFor(files));

        /// <summary>Picks every file staged in <paramref name="backend" /> — the single-input case.</summary>
        public Task<string> Files(TestFileBackend backend)
        {
            ArgumentNullException.ThrowIfNull(backend);
            return Dispatch("files", backend.Payload());
        }

        /// <summary>
        ///     Dispatches any DOM event by name with the event data a browser would send — for what the verbs above do
        ///     not cover: <c>.Raise("click", "{\"clientX\":10}")</c>, <c>.Raise("keydown", "{\"key\":\"Enter\"}")</c>.
        /// </summary>
        public Task<string> Raise(string domEvent, string? jsonPayload = null) => Dispatch(domEvent, jsonPayload);

        /// <summary>The element itself, re-resolved from the current render.</summary>
        public HtmlNode Element => page.Find(selector);

        // Resolved per call, not captured: a handler re-renders, and the node from the previous render is
        // then stale. Re-resolving means `var save = page.On("#save")` keeps working across renders.
        // What page.Type(…) left waiting goes first, as it does in a browser — except ahead of the field's own
        // `input`, `change` and `edit`, which are how a test says exactly what a field sent.
        private async Task<string> Dispatch(string domEvent, string? jsonPayload)
        {
            if (domEvent is not ("input" or "change" or "edit"))
            {
                await page.SendWhatWaits().ConfigureAwait(false);
            }

            return await page.Invoke(page.HandlerIdFor(selector, domEvent), jsonPayload).ConfigureAwait(false);
        }

        private static string JsonValuePayload(string value) =>
            "{\"value\":" + System.Text.Json.JsonSerializer.Serialize(value) + "}";
    }

    private static string Describe(IEnumerable<string> values)
    {
        var list = values.ToList();
        return list.Count == 0 ? "nothing" : string.Join(", ", list);
    }

    // A selector that matches nothing is nearly always a typo or a stale expectation, and the two read very
    // differently. Saying which part of it does match turns "no element matches" into a pointer.
    private string NearMiss(string selector)
    {
        var head = selector.Split([' ', '>'], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        if (head is null || string.Equals(head, selector, StringComparison.Ordinal))
        {
            return string.Empty;
        }

        try
        {
            var partial = FindAll(head);
            return partial.Count == 0
                ? $" Nor does '{head}'."
                : $" '{head}' matches {partial.Count}, so the rest of the selector is what fails.";
        }
        catch (ArgumentException)
        {
            return string.Empty;
        }
    }

    private static string Normalize(string text)
    {
        var sb = new System.Text.StringBuilder(text.Length);
        var space = false;
        foreach (var c in text)
        {
            if (char.IsWhiteSpace(c))
            {
                space = sb.Length > 0;
                continue;
            }

            if (space)
            {
                sb.Append(' ');
                space = false;
            }

            sb.Append(c);
        }

        return sb.ToString();
    }

    /// <summary>
    ///     Dispatches the handler registered under <paramref name="handlerId" /> with an optional JSON event
    ///     payload (e.g. <c>"{\"value\":\"hi\"}"</c> for an input event), then re-renders and returns the new
    ///     <see cref="Html" />. The id must come from the <b>current</b> render (see <see cref="HandlerId" />).
    /// </summary>
    /// <exception cref="ArgumentException">The payload is not valid JSON.</exception>
    /// <exception cref="InvalidOperationException">The id is not a live handler in the current render.</exception>
    public async Task<string> Invoke(string handlerId, string? jsonPayload = null)
    {
        ArgumentNullException.ThrowIfNull(handlerId);

        if (!await DispatchAsync(handlerId, jsonPayload).ConfigureAwait(false))
        {
            throw new InvalidOperationException(
                $"No handler with id '{handlerId}' is registered in the current render. A handler id "
                + "belongs to the component that rendered it, so it survives a re-render but not the "
                + "element leaving the tree or that component rendering a different set of handlers — "
                + "read the id from the current Html (HandlerId(\"click\") / "
                + "Attr(\"data-rask-on-...\")) immediately before invoking.");
        }

        return Render();
    }

    /// <summary>
    ///     Dispatches <paramref name="handlerId" /> if it is live in the current render, re-rendering and
    ///     returning <c>true</c>; returns <c>false</c> — without re-rendering — if no such handler is
    ///     registered. Use this to assert that a handler is <b>gone</b> (a removed element, a disposed
    ///     subtree); <see cref="Invoke" /> is the ergonomic default when you expect it to be there.
    /// </summary>
    /// <exception cref="ArgumentException">The payload is not valid JSON.</exception>
    public async Task<bool> TryInvoke(string handlerId, string? jsonPayload = null)
    {
        ArgumentNullException.ThrowIfNull(handlerId);

        var dispatched = await DispatchAsync(handlerId, jsonPayload).ConfigureAwait(false);
        if (dispatched)
        {
            Render();
        }

        return dispatched;
    }

    // Parses the payload and hands it to the handler. Returns whether the id was live — the throw-vs-bool
    // choice belongs to the callers above. An invalid payload is a caller bug either way, so it always throws.
    private async Task<bool> DispatchAsync(string handlerId, string? jsonPayload)
    {
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(jsonPayload ?? "{}");
        }
        catch (JsonException ex)
        {
            throw new ArgumentException(
                $"jsonPayload must be a JSON object for the event args, e.g. \"{{\\\"value\\\":\\\"hi\\\"}}\". "
                + $"Got: {jsonPayload}", nameof(jsonPayload), ex);
        }

        using (doc)
        {
            // Enter the navigator's handler scope for the dispatch, exactly as a live session does: Go.To,
            // Go.With and Download.File work only inside one, so a page that navigates or exports on click is
            // unit-testable here, not only through Playwright.
            using var scope = ((Navigator)_services.GetService(typeof(Navigator))!).EnterHandler();

            return await _root.TryInvokeHandlerAsync(handlerId, doc.RootElement, _services, _root.LifetimeTokenInternal)
                .ConfigureAwait(false);
        }
    }
}

/// <summary>
///     A rendered component under test whose <see cref="Instance" /> is the component object itself — for
///     asserting against a component's own state, rather than only the markup it produced.
/// </summary>
/// <typeparam name="T">The component's type.</typeparam>
public sealed class Rendered<T> : Rendered
    where T : Component
{
    internal Rendered(Component root, T instance, IServiceProvider services)
        : base(root, services) => Instance = instance;

    /// <summary>
    ///     The component under test — the very object passed to
    ///     <see cref="Rendered.Render{T}(T, IServiceProvider)" />, for the lifetime of this handle. The
    ///     forwarding test root renders it directly rather than reconciling it, so this never becomes a
    ///     different instance behind your back.
    /// </summary>
    public T Instance { get; }
}
