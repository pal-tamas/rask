using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using Rask.Core;
using Rask.Core.Live;
using Rask.Cqrs;
using Rask.Wasm.Tests.Infrastructure;

namespace Rask.Wasm.Tests.Session;

// In the browser: an event published inside the tab reaches its page's listening component, as an event of the page's
// own — after a click in flight, with that event's services, and rendered.
//
// Every listening page in the process hears a published event, so each test closes its page at its end: one the test
// before left open drew its own frame beside this one's, into the same list.
[Collection("WasmSession")]
public sealed class EventListenerTests : ResettingTestBase, IDisposable
{
    private readonly List<string> _frames = [];
    private readonly List<WasmLiveSession> _sessions = [];

    public EventListenerTests()
        : base(LiveDiffMode.DisabledFull) =>
        JSInterop.AppliedFrames = _frames;

    public void Dispose()
    {
        foreach (var session in _sessions)
        {
            session.Dispose();
        }

        JSInterop.AppliedFrames = null;
    }

    [Fact]
    public async Task An_event_published_in_the_tab_reaches_its_page_s_listener_and_is_drawn()
    {
        var (session, services) = NewListeningSession();
        await session.InitialRenderAsync();
        var log = services.GetRequiredService<TabLog>();

        await services.GetRequiredService<IDispatcher>().Publish(new TabNotice(1), TestContext.Current.CancellationToken);
        await WaitFor.True(() => Painted("notices=1"));

        Assert.Equal([1], log.Heard);
    }

    [Fact]
    public async Task A_listener_waits_for_the_click_in_flight()
    {
        var (session, services) = NewListeningSession();
        var html = Html(await session.InitialRenderAsync());
        var log = services.GetRequiredService<TabLog>();

        var click = Click(session, html, "hold");
        await log.ClickReached.Task;
        await services.GetRequiredService<IDispatcher>().Publish(new TabNotice(1), TestContext.Current.CancellationToken);

        // Publish hands the event to the page before it returns: the listener has run by now, or is queued behind the
        // click that holds the session. Then the whole of its handling is waited for, not one line of it.
        var heardWhileHeld = log.Heard.Count;
        log.Open.TrySetResult();
        await click;
        await log.Handled.Task.WaitAsync(WaitFor.HangCeiling, TestContext.Current.CancellationToken);

        Assert.Equal(0, heardWhileHeld);
        Assert.Equal(["click done", "heard"], log.Order);
    }

    [Fact]
    public async Task Each_event_gets_scoped_services_of_its_own()
    {
        var (session, services) = NewListeningSession();
        await session.InitialRenderAsync();
        var log = services.GetRequiredService<TabLog>();
        var dispatcher = services.GetRequiredService<IDispatcher>();

        await dispatcher.Publish(new TabNotice(1), TestContext.Current.CancellationToken);
        await WaitFor.True(() => log.Scoped.Count == 1);
        await dispatcher.Publish(new TabNotice(2), TestContext.Current.CancellationToken);
        await WaitFor.True(() => log.Scoped.Count == 2);

        Assert.NotSame(log.Scoped[0], log.Scoped[1]);
        await WaitFor.True(() => log.Scoped[0].Disposed);
    }

    // An event's render runs on a thread of its own, and the page can close from another while it walks: the teardown
    // copied the very child maps the render was writing ("Destination array is not long enough" out of Dispose).
    // The walk here stops halfway, with the page's children half written, until the page has had its chance to close.
    [Fact]
    public async Task A_page_closed_while_an_event_renders_it_tears_down_all_that_render_mounted()
    {
        var ct = TestContext.Current.CancellationToken;
        var (session, services) = NewSession<ClosingPageApp>(configure: s =>
        {
            EventScopeCatalog.Add(s);
            s.AddRaskCqrs();
            s.AddSingleton<ClosingWalk>();
        });
        _sessions.Add(session);
        await session.InitialRenderAsync();
        var walk = services.GetRequiredService<ClosingWalk>();
        var dispatcher = services.GetRequiredService<IDispatcher>();

        // Off this test's context, so the walk that stops holds a pool thread and not the one this test resumes on.
        var published = Task.Run(() => dispatcher.Publish(new ClosingNotice(), ct), ct);
        await walk.Reached.Task.WaitAsync(WaitFor.HangCeiling, ct);

        // The page closes from another thread. Gated, it waits for the walk; ungated, it tore down past it at once.
        var closed = Task.Run(session.Dispose, ct);
        await Task.WhenAny(closed, Task.Delay(TimeSpan.FromMilliseconds(300), ct));
        walk.Go.Set();
        await closed.WaitAsync(WaitFor.HangCeiling, ct);
        await published.WaitAsync(WaitFor.HangCeiling, ct);

        // Ungated, the teardown ran through the middle of the walk: the walk went on over a disposed page and the late
        // part never came. Gated, the walk finishes its page first, and the teardown then takes down all of it.
        Assert.True(walk.LateMounted, "the event's render finished its page before the teardown");
        Assert.True(walk.LateUnmounted, "the teardown took down the part the render had just mounted");
    }

    private (WasmLiveSession Session, IServiceProvider Services) NewListeningSession()
    {
        var (session, services) = NewSession<TabApp>(configure: s =>
        {
            EventScopeCatalog.Add(s);
            s.AddRaskCqrs();
            s.AddSingleton<TabLog>();
            s.AddScoped<TabScoped>();
        });
        _sessions.Add(session);
        return (session, services);
    }

    // Under the lock the frames are added under (JSInterop.ApplyRender).
    private bool Painted(string text)
    {
        lock (_frames)
        {
            return _frames.Exists(frame => frame.Contains(text, StringComparison.Ordinal));
        }
    }

    private static string Html(byte[] frame)
    {
        using var doc = JsonDocument.Parse(frame.AsMemory());
        return doc.RootElement.TryGetProperty("html", out var html) ? html.GetString()! : doc.RootElement.GetRawText();
    }

    private static Task Click(WasmLiveSession session, string html, string buttonId)
    {
        var handler = Regex.Match(html, $"id=\"{buttonId}\" data-rask-on-click=\"([^\"]+)\"").Groups[1].Value;
        Assert.NotEqual(string.Empty, handler);
        return session.DispatchAsync(Encoding.UTF8.GetBytes($$"""{"id":"{{handler}}","type":"click"}"""));
    }
}

public sealed record TabNotice(int Number) : IEvent;

public sealed class TabLog
{
    public List<int> Heard { get; } = [];

    public List<string> Order { get; } = [];

    public List<TabScoped> Scoped { get; } = [];

    public TaskCompletionSource ClickReached { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public TaskCompletionSource Open { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    // Set as the listener's last step, so what it recorded is all there once this completes.
    public TaskCompletionSource Handled { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
}

public sealed class TabScoped : IDisposable
{
    public bool Disposed { get; private set; }

    public void Dispose() => Disposed = true;
}

public sealed partial class TabApp(TabLog log) : Component, IEventHandler<TabNotice>
{
    public Task Handle(TabNotice e)
    {
        log.Heard.Add(e.Number);
        log.Order.Add("heard");
        log.Scoped.Add(Ambient.Services!.GetRequiredService<TabScoped>());
        log.Handled.TrySetResult();
        return Task.CompletedTask;
    }

    protected override Component? Render() =>
        Div[
            Span[$"notices={log.Heard.Count}"],
            Button.Id("hold").OnClick(HoldAsync)["hold"]
        ];

    private async Task HoldAsync()
    {
        log.ClickReached.TrySetResult();
        await log.Open.Task;
        log.Order.Add("click done");
    }
}

public sealed record ClosingNotice : IEvent;

public sealed class ClosingWalk : IDisposable
{
    public bool Heard { get; set; }

    public TaskCompletionSource Reached { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public ManualResetEventSlim Go { get; } = new();

    private volatile bool _lateMounted;
    private volatile bool _lateUnmounted;

    public bool LateMounted { get => _lateMounted; set => _lateMounted = value; }

    public bool LateUnmounted { get => _lateUnmounted; set => _lateUnmounted = value; }

    public void Dispose() => Go.Dispose();
}

// Stops the event's walk at the top of its own render — its children not yet written — until the test lets it go.
public sealed partial class ClosingPageApp(ClosingWalk walk) : Component, IEventHandler<ClosingNotice>
{
    public Task Handle(ClosingNotice e)
    {
        walk.Heard = true;
        return Task.CompletedTask;
    }

    protected override Component? Render()
    {
        if (walk.Heard && !walk.Reached.Task.IsCompleted)
        {
            walk.Reached.TrySetResult();
            _ = walk.Go.Wait(WaitFor.HangCeiling);
        }

        return Div[Span["held"], walk.Heard ? LatePart : null];
    }
}

// Mounted only by the render the page closes under.
public sealed partial class LatePart(ClosingWalk walk) : Component
{
    protected override Task OnMount()
    {
        walk.LateMounted = true;
        return Task.CompletedTask;
    }

    protected override Task OnUnmount()
    {
        walk.LateUnmounted = true;
        return Task.CompletedTask;
    }

    protected override Component? Render() => Span["late"];
}
