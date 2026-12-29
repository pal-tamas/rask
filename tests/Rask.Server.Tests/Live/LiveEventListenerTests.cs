using System.Net.WebSockets;
using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using Rask.Core;
using Rask.Core.Authentication;
using Rask.Core.Live;
using Rask.Core.Querying;
using Rask.Server.Tests.Infrastructure;

#pragma warning disable RASK019 // test-infra app predates framework-managed <head>

namespace Rask.Server.Tests.Live;

/// <summary>
///     A component that implements <see cref="IEventHandler{TEvent}" /> hears a published event once per open page
///     that has it mounted — in that page's session, after what the page is doing, as its user, rendered once.
/// </summary>
public class LiveEventListenerTests
{
    [Fact]
    public async Task A_published_event_reaches_the_listener_of_every_open_page_as_that_page_s_user()
    {
        using var host = CreateHost();
        await using var alice = await OpenAsync(host, "alice");
        await using var bob = await OpenAsync(host, "bob");
        var log = host.Server.Services.GetRequiredService<ListenerLog>();

        await Task.Run(() => Publish(host, new BoardChanged(1)), TestContext.Current.CancellationToken);
        await alice.Ws.ReceiveUntilAsync(static f => f.Contains("heard=1", StringComparison.Ordinal), "alice's page hears it");
        await bob.Ws.ReceiveUntilAsync(static f => f.Contains("heard=1", StringComparison.Ordinal), "bob's page hears it");

        Assert.Equal(["alice", "bob"], log.HeardBy.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task An_event_published_in_one_hosts_work_reaches_that_hosts_pages_and_not_another_hosts()
    {
        using var first = CreateHost();
        using var second = CreateHost();
        await using var inFirst = await OpenAsync(first, "alice");
        await using var inSecond = await OpenAsync(second, "bob");

        using (Ambient.Enter(first.Server.Services))
        {
            await Publish(first, new BoardChanged(1));
        }

        await inFirst.Ws.ReceiveUntilAsync(static f => f.Contains("heard=1", StringComparison.Ordinal), "the first host's page hears it");
        await inSecond.Session.LastHandlerTask;
        Assert.Equal(["alice"], first.Server.Services.GetRequiredService<ListenerLog>().HeardBy);
        Assert.Empty(second.Server.Services.GetRequiredService<ListenerLog>().HeardBy);
    }

    // What CI once saw as "nobody" was this: the test signed the page in by hand before the attach had adopted its
    // connection's own principal (anonymous), which then replaced it. A delivery runs as the user the page holds
    // when it runs — never one it held before.
    [Fact]
    public async Task A_delivery_runs_as_the_user_the_page_holds_when_it_runs()
    {
        using var host = CreateHost();
        await using var page = await OpenAsync(host, "bob");
        var log = host.Server.Services.GetRequiredService<ListenerLog>();

        await Publish(host, new BoardChanged(1));
        await WaitFor.True(() => log.HeardBy.Count == 1, "the page hears it as bob");
        page.Session.Users.Set(Person("carol"));
        await Publish(host, new BoardChanged(2));
        await WaitFor.True(() => log.HeardBy.Count == 2, "the page hears it as carol");

        Assert.Equal(["bob", "carol"], log.HeardBy);
    }

    [Fact]
    public async Task A_listener_waits_for_the_click_its_page_is_handling()
    {
        using var host = CreateHost();
        await using var page = await OpenAsync(host, "alice");
        var log = host.Server.Services.GetRequiredService<ListenerLog>();

        await page.ClickAsync("hold");
        await log.ClickReached.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await Publish(host, new BoardChanged(1));
        await Task.Delay(200, TestContext.Current.CancellationToken);
        var heardWhileHeld = log.HeardBy.Count;
        log.Open.TrySetResult();
        await WaitFor.True(() => log.HeardBy.Count == 1, "the listener runs once the click is done");

        Assert.Equal(0, heardWhileHeld);
        Assert.Equal(["click done", "heard"], log.Order);
    }

    [Fact]
    public async Task A_delivery_renders_its_page_once()
    {
        using var host = CreateHost();
        await using var page = await OpenAsync(host, "alice");

        await Publish(host, new BoardChanged(1));
        // Delivered first: a delivery is not queued behind the settle's handler, nor it behind the delivery.
        await page.Session.LiveEventsDelivered;
        var frames = await page.Ws.SettledAsync();

        Assert.Single(frames, static f => f.Contains("heard=", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_listener_that_has_left_its_page_hears_nothing()
    {
        using var host = CreateHost();
        await using var page = await OpenAsync(host, "alice");
        var log = host.Server.Services.GetRequiredService<ListenerLog>();
        await page.ClickAsync("hide");

        await Publish(host, new BoardChanged(1));
        await page.Session.LiveEventsDelivered;
        await page.Session.LastHandlerTask;

        Assert.Empty(log.HeardBy);
    }

    [Fact]
    public async Task A_listening_component_is_never_a_service_handler_and_runs_once_per_page()
    {
        using var host = CreateHost();
        await using var page = await OpenAsync(host, "alice");
        var log = host.Server.Services.GetRequiredService<ListenerLog>();
        using var scope = host.Server.Services.CreateScope();
        var handlers = scope.ServiceProvider.GetServices<IEventHandler<BoardChanged>>().ToList();

        await Publish(host, new BoardChanged(1));
        await WaitFor.True(() => log.HeardBy.Count == 1, "the page hears it");

        Assert.Equal([typeof(BoardServiceHandler)], handlers.Select(static h => h.GetType()));
        Assert.Equal(1, log.ServiceHandled);
        Assert.Single(log.HeardBy);
    }

    [Fact]
    public async Task Each_delivery_gets_scoped_services_of_its_own()
    {
        using var host = CreateHost();
        await using var page = await OpenAsync(host, "alice");
        var log = host.Server.Services.GetRequiredService<ListenerLog>();

        await Publish(host, new BoardChanged(1));
        await WaitFor.True(() => log.Scoped.Count == 1, "the first is heard");
        await Publish(host, new BoardChanged(2));
        await WaitFor.True(() => log.Scoped.Count == 2, "the second is heard");

        Assert.NotSame(log.Scoped[0], log.Scoped[1]);
        await WaitFor.True(() => log.Scoped[0].Disposed, "the first delivery's scope is disposed");
    }

    [Fact]
    public async Task A_listener_that_throws_leaves_the_other_pages_and_its_own_next_event_alone()
    {
        using var host = CreateHost();
        await using var alice = await OpenAsync(host, "alice");
        await using var bob = await OpenAsync(host, "bob");
        var log = host.Server.Services.GetRequiredService<ListenerLog>();
        log.ThrowFor = "alice";

        await Publish(host, new BoardChanged(1));
        await bob.Ws.ReceiveUntilAsync(static f => f.Contains("heard=1", StringComparison.Ordinal), "bob's page hears it");
        await alice.Ws.ReceiveUntilAsync(static f => f.Contains("That did not work", StringComparison.Ordinal), "alice's page shows the fault");
        log.ThrowFor = null;
        await Publish(host, new BoardChanged(2));
        await alice.Ws.ReceiveUntilAsync(static f => f.Contains("heard=1", StringComparison.Ordinal), "alice's page hears the next");
        await WaitFor.True(() => log.HeardBy.Count == 3, "bob's page hears the next too");

        Assert.Equal(["alice", "bob", "bob"], log.HeardBy.Order(StringComparer.Ordinal));
    }

    // TA, 2026-12-21: pages whose listeners re-render them several times a second, on a host with a few sessions, took
    // a press 17-44 s to start, or none within 70 s: every delivery waited in the clicks' own queue, each with its whole
    // render, and the press sat behind all of them. A press waits for the render the page is making when it comes —
    // never for the deliveries queued behind that one. Counted in deliveries, not timed: the first delivery is held
    // while the rest are published and the press is sent, so the queue is as long as it can be, every run.
    [Fact]
    public async Task A_press_starts_after_the_delivery_in_progress_not_after_every_delivery_queued()
    {
        using var host = CreateHost();
        await using var alice = await OpenAsync(host, "alice");
        await using var bob = await OpenAsync(host, "bob");
        var log = host.Server.Services.GetRequiredService<ListenerLog>();
        log.HoldFirstTick = true;
        const int ticks = 20;

        await Task.Run(() => host.Server.Services.GetRequiredService<IEvents>().Publish(new Ticked(1), TestContext.Current.CancellationToken), TestContext.Current.CancellationToken);
        await log.TickHeld.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        for (var tick = 2; tick <= ticks; tick++)
        {
            await host.Server.Services.GetRequiredService<IEvents>().Publish(new Ticked(tick), TestContext.Current.CancellationToken);
        }

        await alice.PressAsync("press");
        await WaitFor.True(() => alice.Session.PendingHandlers > 0, "the press is queued");
        log.TickOpen.TrySetResult();
        await WaitFor.True(() => log.Ticks("alice") == ticks && log.Ticks("bob") == ticks, "every tick is heard on both pages");

        var before = log.TicksBefore("alice", "alice pressed");
        Assert.True(before <= 2, $"the press started after {before} of {ticks} deliveries: {string.Join(", ", log.Order)}");
    }

    // TA, 2026-12-22: a pump download saved a record and told the pumps page of it every few milliseconds, and every
    // delivery's render read the page's query again — 1-2.6 s each — so the page fell further behind with every record.
    // The deliveries queued while one runs are handled as one batch, and the batch's render reads once. Counted, not
    // timed: the first delivery is held while the rest are published, so all of them wait behind it, every run.
    [Fact]
    public async Task Saves_made_by_a_batch_of_deliveries_read_the_page_s_query_once_per_batch_not_once_per_save()
    {
        using var host = CreateDownloadHost();
        await using var page = await OpenAsync(host, "alice");
        var ledger = host.Server.Services.GetRequiredService<DownloadLedger>();
        var events = host.Server.Services.GetRequiredService<IEvents>();
        const int saves = 200;
        ledger.HoldFirst = true;

        await Task.Run(() => events.Publish(new LineRecorded(1), TestContext.Current.CancellationToken), TestContext.Current.CancellationToken);
        await ledger.Held.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        for (var line = 2; line <= saves; line++)
        {
            await events.Publish(new LineRecorded(line), TestContext.Current.CancellationToken);
        }

        var readBefore = ledger.LineReads;
        ledger.Open.TrySetResult();
        await page.Ws.ReceiveUntilAsync(static f => f.Contains($"lines={saves}", StringComparison.Ordinal), "the page shows the last save");
        await page.Session.LiveEventsDelivered;

        // The held delivery's render, then one for each batch of the rest.
        var reads = ledger.LineReads - readBefore;
        Assert.True(reads <= 1 + Batches(saves - 1), $"{saves} saves read the page's query {reads} times");
        Assert.Equal(saves, ledger.Lines);
    }

    // The same for a query that reads again on an event (.On<E>()): each event it hears in a batch outdates it, and it is
    // read once as the batch's handlers are done — before the batch's render, so that render shows the new rows.
    [Fact]
    public async Task A_query_that_reads_again_on_an_event_reads_once_per_batch_of_them()
    {
        using var host = CreateDownloadHost();
        await using var page = await OpenAsync(host, "alice");
        var ledger = host.Server.Services.GetRequiredService<DownloadLedger>();
        var events = host.Server.Services.GetRequiredService<IEvents>();
        const int restocks = 200;
        ledger.HoldFirst = true;

        await Task.Run(() => events.Publish(new LineRecorded(1), TestContext.Current.CancellationToken), TestContext.Current.CancellationToken);
        await ledger.Held.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        for (var stock = 1; stock <= restocks; stock++)
        {
            ledger.Stock = stock;
            await events.Publish(new ShelfRestocked(stock), TestContext.Current.CancellationToken);
        }

        var readBefore = ledger.StockReads;
        ledger.Open.TrySetResult();
        await page.Ws.ReceiveUntilAsync(static f => f.Contains($"stock={restocks}", StringComparison.Ordinal), "the page shows the last restock");
        await page.Session.LiveEventsDelivered;

        var reads = ledger.StockReads - readBefore;
        Assert.True(reads <= Batches(restocks), $"{restocks} events read the page's query {reads} times");
    }

    // A row of renders the page's own hooks made is over with the first thing drawn for somebody: that render begins at
    // nought (RenderPace).
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_save_and_a_published_event_draw_a_page_whose_hooks_made_a_row_from_its_beginning(bool published)
    {
        using var host = HawserHost();
        await using var page = await OpenAsync(host, "alice");
        var log = host.Server.Services.GetRequiredService<HawserLog>();
        var events = host.Server.Services.GetRequiredService<IEvents>();
        Volatile.Write(ref log.Steps, 12);
        await events.Publish(new HawserSlipped(), TestContext.Current.CancellationToken);
        await WaitFor.True(() => log.Depths.Any(static depth => depth >= 3), "a row of the page's own, three renders deep");
        var made = log.Depths.Count;

        // One that lands while the row's last hooks still ask goes on with it, so again until they have answered: the row is
        // twelve renders long at most.
        await WaitFor.True(
            async () =>
            {
                if (published)
                {
                    await events.Publish(new HawserSlipped(), TestContext.Current.CancellationToken);
                }
                else
                {
                    SaveARow();
                }

                return log.Depths.Skip(made).Contains(0);
            },
            "a render that begins a row of its own");
    }

    // The page's query answers inside the render that asks it, as a read of a database in memory does. The page and its list
    // both draw it: neither has shown what was there before, so neither asks for another render.
    [Fact]
    public async Task A_save_draws_a_page_whose_query_answers_at_once_once_and_from_the_beginning_of_a_row()
    {
        using var host = HawserHost();
        await using var page = await OpenAsync(host, "alice");
        var log = host.Server.Services.GetRequiredService<HawserLog>();
        await page.Ws.SettledAsync();
        var (made, read) = (log.Depths.Count, Volatile.Read(ref log.Reads));
        const int saves = RenderPace.Streak * 2;

        for (var save = 1; save <= saves; save++)
        {
            SaveARow();
            await page.Ws.SettledAsync();
        }

        Assert.Equal(Enumerable.Repeat(0, saves), log.Depths.Skip(made));
        Assert.Equal(read + saves, log.Reads);
    }

    // The save's notice runs in the hook that saved: the other page's own hooks asked for nothing.
    [Fact]
    public async Task A_save_made_in_a_hook_of_one_page_begins_a_row_on_another()
    {
        using var host = HawserHost();
        await using var saving = await OpenAsync(host, "alice");
        await using var reading = await OpenAsync(host, "bob");
        var log = host.Server.Services.GetRequiredService<HawserLog>();
        await reading.Ws.SettledAsync();
        log.Watched = reading.Session;
        log.Depths.Clear();
        const int saves = 3;

        for (var save = 1; save <= saves; save++)
        {
            log.SavesFrom = saving.Session;
            await saving.Session.RequestRender();
            var drawn = save;
            await WaitFor.True(() => log.Depths.Count >= drawn, $"the other page is drawn for save {save}");
        }

        await reading.Ws.SettledAsync();

        Assert.Equal(Enumerable.Repeat(0, saves), log.Depths);
    }

    private static RaskTestHost HawserHost() => RaskTestHost.Create<HawserApp>(services =>
    {
        services.AddRaskEvents();
        services.AddSingleton<HawserLog>();
    });

    private static void SaveARow() => QueryChanges.Saved([typeof(HawserRow)], QueryChanges.Next(), Clock.Now);

    // Each delivery of a batch is isolated, as each was when it was an event of its own: one that throws is reported, the
    // ones after it in the same batch still run, in the order published, and the page draws the last.
    [Fact]
    public async Task A_delivery_that_throws_in_a_batch_leaves_the_ones_after_it_to_run_in_order()
    {
        using var host = CreateDownloadHost();
        await using var page = await OpenAsync(host, "alice");
        var ledger = host.Server.Services.GetRequiredService<DownloadLedger>();
        var events = host.Server.Services.GetRequiredService<IEvents>();
        ledger.HoldFirst = true;
        ledger.ThrowOn = 3;

        await Task.Run(() => events.Publish(new LineRecorded(1), TestContext.Current.CancellationToken), TestContext.Current.CancellationToken);
        await ledger.Held.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        for (var line = 2; line <= 6; line++)
        {
            await events.Publish(new LineRecorded(line), TestContext.Current.CancellationToken);
        }

        ledger.Open.TrySetResult();
        await page.Ws.ReceiveUntilAsync(static f => f.Contains("lines=6", StringComparison.Ordinal), "the page shows the last line");
        await page.Session.LiveEventsDelivered;

        Assert.Equal([1, 2, 3, 4, 5, 6], ledger.Handled);
    }

    // In a batch nothing renders between two handlers, so a component an earlier handler hid was still mounted and heard
    // its later events — saves, toasts and all — for a component about to leave. When each event rendered on its own, the
    // render after the hide unmounted it and they were dropped. Held, so both events wait in one batch, every run.
    [Fact]
    public async Task A_component_an_earlier_delivery_of_its_batch_hides_hears_nothing_more()
    {
        using var host = CreateAisleHost();
        await using var page = await OpenAsync(host, "alice");
        var aisle = host.Server.Services.GetRequiredService<AisleLog>();

        await HoldThenPublishAsync(host, aisle, static e => e.Publish(new AisleClosed()), static e => e.Publish(new AislePriced(1)));
        await page.Ws.ReceiveUntilAsync(static f => f.Contains("aisle=closed", StringComparison.Ordinal), "the page shows the aisle closed");
        await page.Session.LiveEventsDelivered;

        Assert.Empty(aisle.Priced);
    }

    // The other half: a component under one an earlier handler changed but kept hears its event, in the order
    // published — after the render that shows the change.
    [Fact]
    public async Task A_component_under_one_an_earlier_delivery_changed_but_kept_still_hears_its_event_in_order()
    {
        using var host = CreateAisleHost();
        await using var page = await OpenAsync(host, "alice");
        var aisle = host.Server.Services.GetRequiredService<AisleLog>();

        await HoldThenPublishAsync(
            host,
            aisle,
            static e => e.Publish(new AisleRenamed()),
            static e => e.Publish(new AislePriced(1)),
            static e => e.Publish(new AisleRenamed()),
            static e => e.Publish(new AislePriced(2)));
        await page.Ws.ReceiveUntilAsync(static f => f.Contains("price=2", StringComparison.Ordinal), "the page shows the last price");
        await page.Session.LiveEventsDelivered;

        Assert.Equal(["renamed 1", "priced 1", "renamed 2", "priced 2"], aisle.Order);
    }

    // The first delivery is held while the rest are published, so all of them wait behind it in one batch.
    private static async Task HoldThenPublishAsync(RaskTestHost host, AisleLog aisle, params Func<IEvents, Task>[] rest)
    {
        var events = host.Server.Services.GetRequiredService<IEvents>();
        await Task.Run(() => events.Publish(new AisleHeld(), TestContext.Current.CancellationToken), TestContext.Current.CancellationToken);
        await aisle.Held.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        foreach (var publish in rest)
        {
            await publish(events);
        }

        aisle.Open.TrySetResult();
    }

    private static RaskTestHost CreateAisleHost() =>
        RaskTestHost.Create<AisleApp>(services =>
        {
            services.AddRaskEvents();
            services.AddSingleton<AisleLog>();
        });

    private static int Batches(int deliveries) => (deliveries + Rask.Core.Live.LiveDeliveries.PerBatch - 1) / Rask.Core.Live.LiveDeliveries.PerBatch;

    private static RaskTestHost CreateDownloadHost() =>
        RaskTestHost.Create<DownloadApp>(services =>
        {
            services.AddRaskEvents();
            services.AddSingleton<DownloadLedger>();
        });

    private static Task Publish(RaskTestHost host, BoardChanged e) =>
        host.Server.Services.GetRequiredService<IEvents>().Publish(e);

    private static RaskTestHost CreateHost() =>
        RaskTestHost.Create<ListenerApp>(services =>
        {
            services.AddRaskEvents();
            services.AddSingleton<ListenerLog>();
            services.AddScoped<ListenerScoped>();
        });

    private static async Task<OpenPage> OpenAsync(RaskTestHost host, string user)
    {
        var (ws, session, html) = await AttachAsync(host);

        // Once the attach has adopted the connection's own (anonymous) principal: set before, it would be replaced.
        session.Users.Set(Person(user));
        await ws.SettledAsync();
        return new OpenPage(ws, session, html);
    }

    private static async Task<(WebSocket Ws, LiveSession Session, string Html)> AttachAsync(RaskTestHost host)
    {
        var html = await host.Http.GetStringAsync("/", TestContext.Current.CancellationToken);
        var sessionId = MarkupAssert.SessionId(html);
        var session = host.Store.Peek(sessionId)!;
        var settled = session.AttachesSettled;
        var ws = await host.WebSockets.ConnectAsync(host.WebSocketUri, CancellationToken.None);
        await ws.SendJsonAsync(new { type = "hello", session = sessionId }, ct: TestContext.Current.CancellationToken);
        await ws.AttachedAsync(host, sessionId);
        await WaitFor.True(() => session.AttachesSettled > settled, "the attach has adopted its connection's user");
        await session.LastHandlerTask;
        return (ws, session, html);
    }

    private static ClaimsPrincipal Person(string name) =>
        new(new ClaimsIdentity([new Claim(ClaimTypes.Name, name)], "Test"));

    private sealed class OpenPage(WebSocket ws, LiveSession session, string html) : IAsyncDisposable
    {
        public WebSocket Ws => ws;

        public LiveSession Session => session;

        public async Task ClickAsync(string button)
        {
            var id = Regex.Match(html, "<button[^>]*data-rask-on-click=\"(h\\d+)\"[^>]*>" + button).Groups[1].Value;
            await ws.SendJsonAsync(new { id }, ct: TestContext.Current.CancellationToken);
            if (button != "hold")
            {
                await ws.SettledAsync();
                await session.LastHandlerTask;
            }
        }

        // Sends a press and does not wait for it.
        public Task PressAsync(string button)
        {
            var id = Regex.Match(html, "<button[^>]*data-rask-on-click=\"(h\\d+)\"[^>]*>" + button).Groups[1].Value;
            return ws.SendJsonAsync(new { id }, ct: TestContext.Current.CancellationToken);
        }

        public ValueTask DisposeAsync()
        {
            ws.Dispose();
            return ValueTask.CompletedTask;
        }
    }
}

public sealed record BoardChanged(int Board) : IEvent;

public sealed record Ticked(int Tick) : IEvent;

public sealed class ListenerLog
{
    private readonly Lock _gate = new();
    private int _serviceHandled;

    public List<string> HeardBy { get; } = [];

    public List<string> Order { get; } = [];

    public List<ListenerScoped> Scoped { get; } = [];

    public string? ThrowFor { get; set; }

    public int ServiceHandled => Volatile.Read(ref _serviceHandled);

    public TaskCompletionSource ClickReached { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public TaskCompletionSource Open { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public void Note(string entry)
    {
        lock (_gate)
        {
            Order.Add(entry);
        }
    }

    public void Heard(string user, ListenerScoped scoped)
    {
        lock (_gate)
        {
            HeardBy.Add(user);
            Scoped.Add(scoped);
            Order.Add("heard");
        }
    }

    public void ServiceRan() => Interlocked.Increment(ref _serviceHandled);

    public bool HoldFirstTick { get; set; }

    private int _held;

    // Both pages' first deliveries are held, each with its page's lock.
    public int HeldOne() => Interlocked.Increment(ref _held);

    public TaskCompletionSource TickHeld { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public TaskCompletionSource TickOpen { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public int Ticks(string user)
    {
        lock (_gate)
        {
            return Order.Count(entry => entry.StartsWith(user + " tick", StringComparison.Ordinal));
        }
    }

    public int TicksBefore(string user, string entry)
    {
        lock (_gate)
        {
            var at = Order.IndexOf(entry);
            return Order.Take(at < 0 ? Order.Count : at).Count(e => e.StartsWith(user + " tick", StringComparison.Ordinal));
        }
    }
}

public sealed class ListenerScoped : IDisposable
{
    public bool Disposed { get; private set; }

    public void Dispose() => Disposed = true;
}

// The service handler of the same event: run once per publish, however many pages listen.
public sealed class BoardServiceHandler(ListenerLog log) : IEventHandler<BoardChanged>
{
    public Task Handle(BoardChanged e)
    {
        log.ServiceRan();
        return Task.CompletedTask;
    }
}

public sealed partial class BoardListener(ListenerLog log, IUserProvider users) : Component, IEventHandler<BoardChanged>
{
    private int _heard;

    public async Task Handle(BoardChanged e)
    {
        await Task.Yield();
        var user = users.Current.Identity?.Name ?? "nobody";
        if (user == log.ThrowFor)
        {
            log.Note("threw");
            throw new InvalidOperationException("the board could not be read");
        }

        _heard++;
        log.Heard(user, Ambient.Services!.GetRequiredService<ListenerScoped>());
    }

    protected override Component? Render() => Span[$"heard={_heard}"];
}

// A pump's progress: heard on every tick, and drawn again from inside its own handler, as a pump page does.
public sealed partial class TickListener(ListenerLog log, IUserProvider users) : Component, IEventHandler<Ticked>
{
    private int _tick;

    public async Task Handle(Ticked e)
    {
        var user = users.Current.Identity?.Name ?? "nobody";
        if (e.Tick == 1 && log.HoldFirstTick)
        {
            if (log.HeldOne() == 2)
            {
                log.TickHeld.TrySetResult();
            }

            await log.TickOpen.Task;
        }

        _tick = e.Tick;
        log.Note($"{user} tick {e.Tick}");
        StateHasChanged();
    }

    protected override Component? Render() => Span[$"tick={_tick}"];
}

public sealed partial class ListenerApp(ListenerLog log, IUserProvider users) : Component
{
    private bool _showBoard = true;

    protected override Component? HeadAssets => Title["listeners"];

    protected override Component? Render() =>
        Div[
            _showBoard ? BoardListener : null,
            Button.OnClick(() => _showBoard = false)["hide"],
            Button.OnClick(HoldAsync)["hold"],
            TickListener,
            Button.OnClick(() => log.Note($"{users.Current.Identity?.Name} pressed"))["press"],
            ToastOutlet.Template(static (toasts, _) => Div[toasts.Select(static t => Span.Key(t.Id)[t.Message])])
        ];

    private async Task HoldAsync()
    {
        log.ClickReached.TrySetResult();
        await log.Open.Task;
        log.Note("click done");
    }
}

public sealed record LineRecorded(int Line) : IEvent;

public sealed record ShelfRestocked(int Stock) : IEvent;

/// <summary>An aggregate no other test saves: what the ledger's query reads.</summary>
public sealed class DownloadLine;

/// <summary>An aggregate nothing saves: the shelf's query is read again on its event alone.</summary>
public sealed class DownloadShelfLine;

/// <summary>What the ledger's pages save and read, and how often they read it.</summary>
public sealed class DownloadLedger
{
    private readonly Lock _gate = new();
    private int _lines;
    private int _lineReads;
    private int _stockReads;

    public bool HoldFirst { get; set; }

    public int? ThrowOn { get; set; }

    public TaskCompletionSource Held { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public TaskCompletionSource Open { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public List<int> Handled { get; } = [];

    public int Lines => Volatile.Read(ref _lines);

    public int LineReads => Volatile.Read(ref _lineReads);

    public int StockReads => Volatile.Read(ref _stockReads);

    public int Stock { get; set; }

    // A line handled, saved or not, in the order its handler ran.
    public void Note(int line)
    {
        lock (_gate)
        {
            Handled.Add(line);
        }
    }

    // A save of a line: committed, and told to the queries that read lines, as Rask.Data tells them.
    public void Save(int line)
    {
        Note(line);

        Volatile.Write(ref _lines, line);
        QueryChanges.Saved([typeof(DownloadLine)], QueryChanges.Next(), Clock.Now);
    }

    public string ReadLines()
    {
        Interlocked.Increment(ref _lineReads);
        return $"lines={Lines}";
    }

    public string ReadStock()
    {
        Interlocked.Increment(ref _stockReads);
        return $"stock={Stock}";
    }
}

// A pump page: told of every record the download saves, and showing the saved lines through a query that reads them.
public sealed partial class DownloadListener(DownloadLedger ledger) : Component, IEventHandler<LineRecorded>
{
    private Query<string> Lines => Query(new QuerySite([typeof(DownloadLine)], null), _ => Task.FromResult(ledger.ReadLines()));

    public async Task Handle(LineRecorded e)
    {
        if (e.Line == 1 && ledger.HoldFirst)
        {
            ledger.Held.TrySetResult();
            await ledger.Open.Task;
        }

        if (e.Line == ledger.ThrowOn)
        {
            ledger.Note(e.Line);
            throw new InvalidOperationException("the line could not be saved");
        }

        ledger.Save(e.Line);
    }

    protected override Component? Render() => Span[Lines.Data ?? "lines=none"];
}

// A query over a service that names the event changing it, read again on each through the registration the generator
// writes for .On<E>(): ReloadOn.
public sealed partial class DownloadShelf(DownloadLedger ledger) : Component
{
    private Query<string> Stock => Query(new QuerySite([typeof(DownloadShelfLine)], null), _ => Task.FromResult(ledger.ReadStock())).On<ShelfRestocked>();

    protected override Component? Render() => Span[Stock.Data ?? "stock=none"];
}

public sealed partial class DownloadApp : Component
{
    protected override Component? HeadAssets => Title["ledger"];

    protected override Component? Render() =>
        Div[
            DownloadListener,
            DownloadShelf,
            ToastOutlet.Template(static (toasts, _) => Div[toasts.Select(static t => Span.Key(t.Id)[t.Message])])
        ];
}

public sealed record AisleHeld : IEvent;

public sealed record AisleClosed : IEvent;

public sealed record AisleRenamed : IEvent;

public sealed record AislePriced(int Price) : IEvent;

/// <summary>What the aisle's components heard, in the order their handlers ran.</summary>
public sealed class AisleLog
{
    private readonly Lock _gate = new();

    public TaskCompletionSource Held { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public TaskCompletionSource Open { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public List<string> Order { get; } = [];

    public List<int> Priced { get; } = [];

    public void Note(string entry)
    {
        lock (_gate)
        {
            Order.Add(entry);
        }
    }

    public void Price(int price)
    {
        lock (_gate)
        {
            Priced.Add(price);
            Order.Add($"priced {price}");
        }
    }
}

// The aisle: holds the batch's first event, and shows its price tag until it is closed.
public sealed partial class AisleKeeper(AisleLog log) : Component, IEventHandler<AisleHeld>, IEventHandler<AisleClosed>, IEventHandler<AisleRenamed>
{
    private bool _open = true;
    private int _name;

    public async Task Handle(AisleHeld e)
    {
        log.Held.TrySetResult();
        await log.Open.Task;
    }

    public Task Handle(AisleClosed e)
    {
        _open = false;
        return Task.CompletedTask;
    }

    public Task Handle(AisleRenamed e)
    {
        _name++;
        log.Note($"renamed {_name}");
        return Task.CompletedTask;
    }

    protected override Component? Render() =>
        Div[Span[$"aisle={(_open ? "open" : "closed")} name={_name}"], _open ? AislePriceTag : null];
}

// The price tag, inside the aisle: what an aisle that closes takes off the page.
public sealed partial class AislePriceTag(AisleLog log) : Component, IEventHandler<AislePriced>
{
    private int _price;

    public Task Handle(AislePriced e)
    {
        _price = e.Price;
        log.Price(e.Price);
        return Task.CompletedTask;
    }

    protected override Component? Render() => Span[$"price={_price}"];
}

public sealed partial class AisleApp : Component
{
    protected override Component? HeadAssets => Title["aisle"];

    protected override Component? Render() =>
        Div[
            AisleKeeper,
            ToastOutlet.Template(static (toasts, _) => Div[toasts.Select(static t => Span.Key(t.Id)[t.Message])])
        ];
}

public sealed record HawserSlipped : IEvent;

public sealed class HawserRow;

// How deep each render of the page was in its row, how often its rows were read, and how many more its child is handed
// something new in.
public sealed class HawserLog
{
    public int Steps;

    public int Reads;

    public System.Collections.Concurrent.ConcurrentQueue<int> Depths { get; } = new();

    /// <summary>The one page whose renders are noted; every page's when null.</summary>
    public object? Watched { get; set; }

    /// <summary>The page whose child saves a row in a hook once it is drawn next.</summary>
    public object? SavesFrom;
}

// Reads rows, hears an event, and hands its child something new in as many renders as it is told to.
public sealed partial class HawserApp(HawserLog log) : Component, IEventHandler<HawserSlipped>
{
    private readonly object _still = new();

    private Query<int> Rows =>
        Query(new QuerySite([typeof(HawserRow)], null), _ => Task.FromResult(Interlocked.Increment(ref log.Reads)));

    public Task Handle(HawserSlipped e) => Task.CompletedTask;

    protected override bool BypassRenderCache => true;

    protected override Component? HeadAssets => Title["hawser"];

    protected override Component? Render()
    {
        if (log.Watched is null || ReferenceEquals(log.Watched, RenderHandle))
        {
            log.Depths.Enqueue(RenderHandle!.RendersInARow);
        }

        var saves = Interlocked.CompareExchange(ref log.SavesFrom, null, RenderHandle) == RenderHandle;
        return Div[
            $"page {Rows.Data}.",
            HawserList.Of(Rows),
            HawserKnot.Saves(saves).Asked(saves || Interlocked.Decrement(ref log.Steps) >= 0 ? new object() : _still)
        ];
    }
}

// Draws the page's rows too, as a table handed the query does.
public sealed partial class HawserList : Component
{
    public Query<int>? Of { get; set; }

    protected override Component? Render() => Span[$"list {Of?.Data}."];
}

// Reads again whenever it is handed something new; the answer comes between renders.
public sealed partial class HawserKnot : Component
{
    public object? Asked { get; set; }

    public bool? Saves { get; set; }

    protected override async Task OnUpdated()
    {
        var saves = Saves == true;
        await BetweenRenders.Of(RenderHandle!);
        if (saves)
        {
            QueryChanges.Saved([typeof(HawserRow)], QueryChanges.Next(), Clock.Now);
        }
    }

    protected override Component? Render() => Span["knot"];
}
