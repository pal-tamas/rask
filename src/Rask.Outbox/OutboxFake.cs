using Microsoft.Extensions.DependencyInjection;
using Rask.Batteries;
using Rask.Cqrs;
using Rask.Data;

namespace Rask.Outbox;

/// <summary>Every event a test stored for its durable handlers, and the sentences that ask about them.</summary>
public sealed class OutboxFake : IDisposable
{
    private readonly List<IEvent> _stored = [];
    private readonly List<Pending> _pending = [];
    private readonly OutboxFake? _previous;
    private readonly Lock _gate = new();
    private int _ran;

    internal OutboxFake()
    {
        _previous = Outbox.Faked.Value;
        Outbox.Faked.Value = this;
    }

    /// <summary>
    ///     Asks about what was stored: <c>outbox.Stored&lt;OrderPlaced&gt;().Once()</c>,
    ///     <c>outbox.Stored&lt;OrderPlaced&gt;().None()</c>. An event counts once, however many durable handlers
    ///     it has. <c>Only()</c> hands back the one that matched, to assert on the event itself.
    /// </summary>
    /// <typeparam name="TEvent">The event to ask about.</typeparam>
    public Counting<TEvent> Stored<TEvent>()
        where TEvent : IEvent
    {
        lock (_gate)
        {
            // What was stored INSTEAD — the half of a failing expectation that says where to look.
            var others = _stored.Count == 0
                ? "Nothing was stored at all."
                : $"Stored instead: {string.Join(", ", _stored.Select(e => e.GetType().Name))}.";

            return new Counting<TEvent>(
                [.. _stored.OfType<TEvent>()], typeof(TEvent).Name, "stored", static e => e.ToString() ?? "", others);
        }
    }

    /// <summary>
    ///     Runs every recorded durable handler that has not run yet, for real, as the tenant and user who
    ///     raised its event: <c>await outbox.Run();</c>. An event a running handler publishes is recorded and
    ///     its durable handlers run in the same call. A handler that throws lets its exception out.
    /// </summary>
    public async Task Run(CancellationToken cancellationToken = default)
    {
        while (Next() is { } next)
        {
            var scope = next.Scopes.CreateAsyncScope();
            await using (scope.ConfigureAwait(false))
            {
                using var tenant = next.Tenant is { } owner ? TenantInFlight.Use(owner) : null;
                using var user = Current.UseUser(next.User);
                using var system = SystemWork.Use(next.User is null);

                // Work in progress, as the processor makes it: `Jobs.Enqueue` and `Mail.Send` reach the app from here.
                using var work = Ambient.Enter(scope.ServiceProvider);
                using var actor = WorkActor.Stamp(scope.ServiceProvider);
                using var cancellation = Ambient.Enter(cancellationToken);
                var handler = CqrsRegistry.FindDurableHandler(next.Handler)
                    ?? throw new InvalidOperationException($"No durable handler '{next.Handler}'.");
                await handler(scope.ServiceProvider, next.Event, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    /// <summary>Forgets everything recorded, without putting the real outbox back.</summary>
    public void Clear()
    {
        lock (_gate)
        {
            _stored.Clear();
            _pending.Clear();
            _ran = 0;
        }
    }

    /// <summary>Puts the real outbox back.</summary>
    public void Dispose() => Outbox.Faked.Value = _previous;

    /// <summary>Records <paramref name="e" /> once per durable handler, where the outbox would have written a row each.</summary>
    internal void Record(IEvent e, IReadOnlyList<string> handlers, IServiceScopeFactory scopes) => Keep(Hold(e, handlers, scopes));

    /// <summary>
    ///     <paramref name="e" /> as the outbox would write it now — its tenant and user taken at this moment — kept back
    ///     until <see cref="Keep" /> is told the save that raised it committed.
    /// </summary>
    /// <param name="e">The event.</param>
    /// <param name="handlers">Its durable handlers.</param>
    /// <param name="scopes">The app's scopes, which a handler runs in.</param>
    /// <param name="tenant">The tenant of the aggregate that raised it, or null for the tenant in flight.</param>
    internal static Held Hold(IEvent e, IReadOnlyList<string> handlers, IServiceScopeFactory scopes, Guid? tenant = null)
    {
        var owner = tenant ?? TenantInFlight.Key;
        return new(e, [.. handlers.Select(handler => new Pending(e, handler, owner, CurrentUser.Id, scopes))]);
    }

    /// <summary>Records what <see cref="Hold" /> kept back: the save that raised it committed.</summary>
    internal void Keep(Held held)
    {
        // Committed, so a lifecycle event made before its aggregate was keyed has its key now.
        var keyed = LifecycleEvents.Keyed(held.Event);
        lock (_gate)
        {
            _stored.Add(keyed);
            _pending.AddRange(held.Runs.Select(run => run with { Event = keyed }));
        }
    }

    private Pending? Next()
    {
        lock (_gate)
        {
            return _ran < _pending.Count ? _pending[_ran++] : null;
        }
    }

    /// <summary>An event raised by a save that has not committed yet, and the run each of its durable handlers would get.</summary>
    internal sealed record Held(IEvent Event, IReadOnlyList<Pending> Runs);

    /// <summary>One durable handler's run of an event, as the tenant and user who raised it.</summary>
    internal sealed record Pending(IEvent Event, string Handler, Guid? Tenant, Guid? User, IServiceScopeFactory Scopes);
}
