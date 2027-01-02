using Microsoft.Extensions.DependencyInjection;

namespace Rask.EventTests;

/// <summary>
///     A handler takes no cancellation token — it reads <c>Current.Cancellation</c>. So a token handed to
///     a publish is only real if the publish OPENS it as the work in progress's. It did not, once: the
///     parameter was accepted, passed one frame into the generated invoker, and dropped before the handler
///     looked for it. Everything compiled, and the job processor's shutdown grace cancelled nothing.
/// </summary>
public sealed class DispatchCancellationTests
{
    private static ServiceProvider Build(TokenSeen seen)
    {
        var services = new ServiceCollection();
        services.AddSingleton(new Recorder());
        services.AddSingleton(seen);
        services.AddRaskEvents();
        return services.BuildServiceProvider();
    }

    [Fact]
    public async Task The_token_handed_to_a_publish_is_the_one_the_handler_reads()
    {
        var seen = new TokenSeen();
        await using var sp = Build(seen);
        using var cts = new CancellationTokenSource();

        await sp.GetRequiredService<IEvents>().Publish(new WhatCanCancelMe(), cts.Token);

        Assert.Equal(cts.Token, seen.Token);
    }

    [Fact]
    public async Task Cancelling_that_token_cancels_the_handler_mid_call()
    {
        await using var sp = Build(new TokenSeen());
        using var cts = new CancellationTokenSource();

        var publish = sp.GetRequiredService<IEvents>().Publish(new ParkUntilCancelled(), cts.Token);
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => publish.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_publish_given_no_token_keeps_the_one_already_in_scope()
    {
        // What makes `Events.Publish(e)` inside a request or a job cancel with it: the publish adds
        // nothing of its own, so the scope the host opened is still the one the handler reads.
        var seen = new TokenSeen();
        await using var sp = Build(seen);
        using var cts = new CancellationTokenSource();

        using var outer = Ambient.Enter(cts.Token);
#pragma warning disable xUnit1051 // the missing token is the point: the publish must keep the one in scope
        await sp.GetRequiredService<IEvents>().Publish(new WhatCanCancelMe());
#pragma warning restore xUnit1051

        Assert.Equal(cts.Token, seen.Token);
    }

    [Fact]
    public async Task The_scope_a_publish_opens_ends_with_it()
    {
        // A publish must not leave its token behind for whatever the caller does next, which is what an
        // AsyncLocal written without a matching scope would do.
        await using var sp = Build(new TokenSeen());
        using var cts = new CancellationTokenSource();

        await sp.GetRequiredService<IEvents>().Publish(new WhatCanCancelMe(), cts.Token);

        Assert.False(Ambient.CancellationToken.CanBeCanceled);
    }

    [Fact]
    public async Task A_publish_given_no_token_hands_the_one_in_scope_to_its_invoker()
    {
        using var events = EventTable.Isolate(withTheProcess: true);
        var seen = default(CancellationToken);
        events.RegisterEvent(typeof(HappenedElsewhere), (_, _, token) =>
        {
            seen = token;
            return Task.CompletedTask;
        });
        await using var sp = Build(new TokenSeen());
        using var cts = new CancellationTokenSource();

        using (Ambient.Enter(cts.Token))
        {
#pragma warning disable xUnit1051 // the missing token is the point: the publish must hand on the one in scope
            await sp.GetRequiredService<IEvents>().Publish(new HappenedElsewhere());
#pragma warning restore xUnit1051
        }

        Assert.Equal(cts.Token, seen);
    }

    private sealed record HappenedElsewhere : IEvent;
}
