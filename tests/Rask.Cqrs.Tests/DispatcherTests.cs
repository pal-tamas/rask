using Microsoft.Extensions.DependencyInjection;

namespace Rask.Cqrs.Tests;

public sealed class DispatcherTests
{
    private static ServiceProvider Build(Action<CqrsOptions>? configure = null, Recorder? recorder = null)
    {
        var services = new ServiceCollection();
        services.AddSingleton(recorder ?? new Recorder());
        services.AddSingleton(new TokenSeen());
        services.AddRaskCqrs(configure);
        return services.BuildServiceProvider();
    }

    [Fact]
    public async Task Publish_runs_every_handler_in_registration_order()
    {
        var recorder = new Recorder();
        await using var sp = Build(recorder: recorder);

        await sp.GetRequiredService<IDispatcher>().Publish(new Pinged("go"), TestContext.Current.CancellationToken);

        Assert.Equal(new[] { "A:go", "B:go" }, recorder.Entries);
    }

    [Fact]
    public async Task Publish_with_no_handlers_is_a_noop()
    {
        await using var sp = Build();
        await sp.GetRequiredService<IDispatcher>().Publish(new Unheard(), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task The_WhenAll_strategy_runs_all_event_handlers()
    {
        var recorder = new Recorder();
        await using var sp = Build(o => o.EventPublishStrategy = EventPublishStrategy.WhenAll, recorder);

        await sp.GetRequiredService<IDispatcher>().Publish(new Pinged("w"), TestContext.Current.CancellationToken);

        Assert.Equal(2, recorder.Entries.Count);
        Assert.Contains("A:w", recorder.Entries);
        Assert.Contains("B:w", recorder.Entries);
    }

    [Fact]
    public async Task Registering_twice_is_idempotent_so_each_handler_runs_once()
    {
        var recorder = new Recorder();
        var services = new ServiceCollection();
        services.AddSingleton(recorder);
        services.AddSingleton(new TokenSeen());
        // A shared library and the app host both register; the second call must be a no-op.
        services.AddRaskCqrs();
        services.AddRaskCqrs(o => o.EventPublishStrategy = EventPublishStrategy.WhenAll);
        await using var sp = services.BuildServiceProvider();

        await sp.GetRequiredService<IDispatcher>().Publish(new Pinged("once"), TestContext.Current.CancellationToken);

        Assert.Equal(new[] { "A:once", "B:once" }, recorder.Entries);
    }

    [Fact]
    public async Task Sequential_publish_stops_on_the_first_handler_failure_and_rethrows()
    {
        var recorder = new Recorder();
        // Default fan-out: Sequential + StopOnFirstEventException = true.
        await using var sp = Build(recorder: recorder);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => sp.GetRequiredService<IDispatcher>().Publish(new Grumble("x"), TestContext.Current.CancellationToken));

        Assert.StartsWith("boom-", ex.Message); // the handler's own exception, rethrown as-is
        // Halted: the run stopped at the first failure, so not every handler recorded.
        Assert.True(
            recorder.Entries.Count < 3,
            $"Expected the run to halt before all three handlers ran; saw [{string.Join(", ", recorder.Entries)}].");
    }

    [Fact]
    public async Task Sequential_publish_without_stop_runs_all_handlers_and_aggregates_failures()
    {
        var recorder = new Recorder();
        await using var sp = Build(o => o.StopOnFirstEventException = false, recorder);

        var ex = await Assert.ThrowsAsync<AggregateException>(
            () => sp.GetRequiredService<IDispatcher>().Publish(new Grumble("x"), TestContext.Current.CancellationToken));

        Assert.Equal(2, ex.InnerExceptions.Count); // both throwing handlers surfaced
        Assert.Equal(3, recorder.Entries.Count);   // every handler ran despite the earlier failure
    }

    [Fact]
    public async Task A_WhenAll_publish_starts_every_handler_then_surfaces_a_failure()
    {
        var recorder = new Recorder();
        await using var sp = Build(o => o.EventPublishStrategy = EventPublishStrategy.WhenAll, recorder);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => sp.GetRequiredService<IDispatcher>().Publish(new Grumble("x"), TestContext.Current.CancellationToken));

        Assert.Equal(3, recorder.Entries.Count); // all handlers were started before any faulted
    }
}
