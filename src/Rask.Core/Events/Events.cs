using System.Collections.Immutable;
using Microsoft.Extensions.DependencyInjection;

namespace Rask;

/// <summary>
///     Events, with nothing injected — from anywhere:
/// </summary>
/// <remarks>
///     <code>
///     await Events.Publish(new OrderPlaced(order.Id));
///     </code>
///     <para>
///         Inside work in progress — a handler, a render, a request, a job — each call reaches the
///         <see cref="IEvents" /> of that work, and the handlers it reaches are cancelled with it.
///     </para>
///     <para>
///         Outside any — a <c>BackgroundService</c>, a timer, a webhook — the call opens a scope of its own and
///         disposes it once the handler has finished, so a singleton publishes with the same line a page does.
///     </para>
///     <para>A test puts a fake in the way of publishing with <c>using var events = Events.Fake();</c>.</para>
/// </remarks>
public static class Events
{
    // Every container that has events and is not disposed. A call outside any work goes to the one its flow belongs to:
    // the host whose start it came from, then the container it last asked for IEvents. A flow that knows neither has one
    // to go to only while there is one; among several it is told so, rather than heard by another app's handlers.
    private static ImmutableArray<EventsRoot> _roots = [];
    private static readonly AsyncLocal<EventsRoot?> HostRoot = new();
    private static readonly AsyncLocal<EventsRoot?> MetRoot = new();

    // How many fakes are open anywhere, so a publish outside any test reads one integer and not the AsyncLocal.
    private static int _open;

    /// <summary>What <c>Events.Fake()</c> put in the way of publishing, for this test's flow alone.</summary>
    internal static readonly AsyncLocal<EventsFake?> Faked = new();

    /// <summary>Whether this flow delivers durable handlers here and now (<see cref="EventsFake.Deliver" />).</summary>
    internal static readonly AsyncLocal<bool> Inline = new();

    /// <summary>Whether a call has an app to reach: work is in progress, or the app has started.</summary>
    public static bool IsOn => Ambient.Services?.GetService<IEvents>() is not null || Root() is not null;

    /// <summary>Publishes <paramref name="e" />: every subscription watching it is told, and every handler of it runs.</summary>
    public static Task Publish<TEvent>(TEvent e, CancellationToken cancellationToken = default)
        where TEvent : IEvent
    {
        ArgumentNullException.ThrowIfNull(e);

        // A test's Events.Fake() records it here even with no app to reach, as Jobs.Fake() takes an enqueue — and boots
        // no test app for it: only the work already in progress is kept. Outside any work it keeps no services: the
        // root may be gone by its Run(), which then reaches the app as this would.
        if (Recorded(e, Ambient.Services))
        {
            return Task.CompletedTask;
        }

        var work = Ambient.Needed;
        return work is not null
            ? Of(work).Publish(e, cancellationToken)
            : Alone(e, static (events, published, ct) => events.Publish(published, ct), cancellationToken);
    }

    /// <summary>
    ///     Takes the place of publishing for this test, recording every event instead of running its handlers, until the
    ///     returned fake is disposed:
    /// </summary>
    /// <remarks>
    ///     <code>
    ///     using var events = Events.Fake();
    ///
    ///     await driver.ChangeChips(chips);
    ///
    ///     events.Raised&lt;DriverChipsChanged&gt;().Once();
    ///     events.Raised&lt;DriverChipsChanged&gt;().Where(e =&gt; e.DriverId == driver.Id).Once();
    ///     </code>
    ///     <para>
    ///         It records what <c>Events.Publish</c> (or an injected <see cref="IEvents" />) is handed, and so the
    ///         domain events an aggregate raises, which its save publishes once the change commits (with
    ///         <c>AddRaskEvents()</c> registered, as a <c>RaskApp</c> has it).
    ///     </para>
    ///     <para>
    ///         Nothing runs until the test says so, as with <c>Jobs.Fake()</c>: no handler, no subscription, no open page
    ///         hears a recorded event. <c>await events.Run()</c> publishes every recorded event for real; without it the
    ///         test asserts that the event was <em>published</em>. A durable handler the outbox already stored in the save's
    ///         transaction is the outbox's to run (<c>Outbox.Fake()</c>). Scoped to the test's own flow, so tests running
    ///         in parallel never see each other's events.
    ///     </para>
    /// </remarks>
    public static EventsFake Fake() => new();

    /// <summary>
    ///     Whether a fake of this flow is recording: a save raises every lifecycle event then, heard or not, so a test can
    ///     assert it. Read by Rask.Data.
    /// </summary>
    [System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
    public static bool Recording => Volatile.Read(ref _open) > 0 && Faked.Value is not null;

    /// <summary>
    ///     Delivers every event the test's open fake recorded — to its durable handlers too, here and now:
    ///     <c>await Events.Deliver();</c> after the save whose handlers the test is about.
    /// </summary>
    /// <param name="cancellationToken">Cancels the handlers.</param>
    /// <exception cref="InvalidOperationException">No <c>Events.Fake()</c> is open in this test.</exception>
    public static Task Deliver(CancellationToken cancellationToken = default) =>
        (Faked.Value ?? throw new InvalidOperationException(
            "Events.Deliver() delivers what Events.Fake() recorded: open one first — using var events = Events.Fake();"))
        .Deliver(cancellationToken);

    /// <summary>A container with events was built: a call outside any work can open its scope from it.</summary>
    internal static void Add(EventsRoot root) => ImmutableInterlocked.Update(ref _roots, static (roots, one) => roots.Add(one), root);

    /// <summary>It is being disposed: nothing is published into it any more.</summary>
    internal static void Remove(EventsRoot root) => ImmutableInterlocked.Update(ref _roots, static (roots, one) => roots.Remove(one), root);

    /// <summary>The calling flow asked <paramref name="root" />'s container for its events, and publishes into it from here on.</summary>
    /// <remarks>Not async, so the mark stays in the flow of whatever calls it.</remarks>
    internal static void Meet(EventsRoot root)
    {
        if (!ReferenceEquals(MetRoot.Value, root))
        {
            MetRoot.Value = root;
        }
    }

    /// <summary>
    ///     A host starting with <paramref name="root" />: the flow it starts its hosted services in — which they keep —
    ///     publishes into it from outside any work.
    /// </summary>
    /// <remarks>Not async, so the mark stays in the flow of the host's start, which goes on to start the rest.</remarks>
    internal static void StartHost(EventsRoot root) => HostRoot.Value = root;

    internal static void Opened() => Interlocked.Increment(ref _open);

    internal static void Closed() => Interlocked.Decrement(ref _open);

    /// <summary>
    ///     Whether a fake of this flow took <paramref name="e" />, so it must not be published: recorded, with the services
    ///     its later <c>Run()</c> publishes it from.
    /// </summary>
    internal static bool Recorded(IEvent e, IServiceProvider? services) =>
        Volatile.Read(ref _open) > 0 && Faked.Value is { } fake && fake.Record(e, services);

    private static IEvents Of(IServiceProvider services) =>
        services.GetService<IEvents>()
        ?? throw new InvalidOperationException(
            "Events are not running in this app. A RaskApp and a WebAssembly host always have them, and a hand-wired "
            + "host calls builder.Services.AddRaskEvents().");

    // Awaits the handler before the scope goes: disposing it underneath would take away the services it was given.
    private static async Task Alone<TMessage>(
        TMessage message, Func<IEvents, TMessage, CancellationToken, Task> call, CancellationToken cancellationToken)
    {
        var scope = (Root() ?? throw NoRoot()).Services.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            using var work = Ambient.Enter(scope.ServiceProvider);
            await call(Of(scope.ServiceProvider), message, cancellationToken).ConfigureAwait(false);
        }
    }

    // What a stopped host left running is that host's still, so it is not handed to another.
    private static EventsRoot? Root()
    {
        if (HostRoot.Value is { } host)
        {
            return host.IsGone ? null : host;
        }

        if (MetRoot.Value is { IsGone: false } met)
        {
            return met;
        }

        return _roots is [var only] ? only : null;
    }

    private static InvalidOperationException NoRoot() => new((HostRoot.Value, _roots.Length) switch
    {
        ({ }, _) => "Events.Publish was called after the app it belongs to was disposed, so there is no app to reach. Stop the "
            + "work that publishes with the host: a BackgroundService ends when its stoppingToken is cancelled.",
        (_, > 1) => "Events.Publish was called outside any work while several apps run in this process, and nothing says which "
            + "of them it belongs to. Inject IEvents from the app's services and publish through it, or call Events.Fake() in "
            + "a test that only asserts what was published.",
        _ => "Events.Publish was called before the app started, so there is no app to reach. Call it once the host is "
            + "built, or inject IEvents where a scope is already to hand.",
    });
}
