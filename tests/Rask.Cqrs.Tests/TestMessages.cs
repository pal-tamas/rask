using System.Collections.Concurrent;

namespace Rask.Cqrs.Tests;

// A shared, per-instance sink so tests can assert what ran and in what order without static state.
public sealed class Recorder
{
    public ConcurrentQueue<string> Log { get; } = new();

    public void Add(string entry) => Log.Enqueue(entry);

    public IReadOnlyList<string> Entries => Log.ToArray();
}

// ---- Event with two handlers ----
public sealed record Pinged(string Message) : IEvent;

public sealed class PingedHandlerA(Recorder recorder) : IEventHandler<Pinged>
{
    public Task Handle(Pinged e)
    {
        recorder.Add($"A:{e.Message}");
        return Task.CompletedTask;
    }
}

public sealed class PingedHandlerB(Recorder recorder) : IEventHandler<Pinged>
{
    public Task Handle(Pinged e)
    {
        recorder.Add($"B:{e.Message}");
        return Task.CompletedTask;
    }
}

// ---- Event nobody handles ----
public sealed record Unheard : IEvent;

// ---- An event whose handlers fail, for the publish failure-mode tests. One succeeds and two
// throw; the throwing handlers are async (record, yield, then throw) so under WhenAll every handler's
// task is started before any of them faults. ----
public sealed record Grumble(string Tag) : IEvent;

public sealed class GrumbleOk(Recorder recorder) : IEventHandler<Grumble>
{
    public Task Handle(Grumble e)
    {
        recorder.Add($"ok:{e.Tag}");
        return Task.CompletedTask;
    }
}

public sealed class GrumbleBoomOne(Recorder recorder) : IEventHandler<Grumble>
{
    public async Task Handle(Grumble e)
    {
        recorder.Add($"boom1:{e.Tag}");
        await Task.Yield();
        throw new InvalidOperationException("boom-1");
    }
}

public sealed class GrumbleBoomTwo(Recorder recorder) : IEventHandler<Grumble>
{
    public async Task Handle(Grumble e)
    {
        recorder.Add($"boom2:{e.Tag}");
        await Task.Yield();
        throw new InvalidOperationException("boom-2");
    }
}

// ---- The token a publish is given, as the handler sees it. A handler takes no token: it reads
// Current.Cancellation, so this is the only way to observe what the publish actually opened. ----
public sealed class TokenSeen
{
    public CancellationToken Token { get; set; }
}

public sealed record WhatCanCancelMe : IEvent;

public sealed class WhatCanCancelMeHandler(TokenSeen seen) : IEventHandler<WhatCanCancelMe>
{
    public Task Handle(WhatCanCancelMe e)
    {
        seen.Token = Current.Cancellation;
        return Task.CompletedTask;
    }
}

public sealed record ParkUntilCancelled : IEvent;

public sealed class ParkUntilCancelledHandler : IEventHandler<ParkUntilCancelled>
{
    public Task Handle(ParkUntilCancelled e) =>
        Task.Delay(Timeout.Infinite, Current.Cancellation);
}
