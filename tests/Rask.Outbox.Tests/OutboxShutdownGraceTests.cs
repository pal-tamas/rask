using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Rask.Tests.Shared;

namespace Rask.Outbox.Tests;

/// <summary>An event whose handler parks until the test releases it — the lever for the shutdown-grace tests.</summary>
public sealed record GatedEvent : IEvent;

/// <summary>Latches for driving a handler across a shutdown: entered → (test acts) → released.</summary>
public sealed class OutboxGate
{
    public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource Completed { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
}

public sealed class GatedEventHandler(OutboxGate gate) : IDurableHandler<GatedEvent>
{
    public async Task Handle(GatedEvent notification)
    {
        gate.Entered.TrySetResult();
        // Observes the token, so a grace expiry actually cancels it.
        await gate.Release.Task.WaitAsync(Current.Cancellation).ConfigureAwait(false);
        gate.Completed.TrySetResult();
    }
}

/// <summary>
///     What happens to an outbox message that is already being published when the host is asked to stop.
///     Before <c>ShutdownGracePeriod</c>, the host's stopping token went straight into the handler, so
///     <c>SIGTERM</c> cancelled a publish mid-call.
/// </summary>
public sealed class OutboxShutdownGraceTests : IDisposable
{
    private readonly InMemorySqlite _db = new();
    private ServiceProvider? _provider;

    public void Dispose()
    {
        _provider?.Dispose();
        _db.Dispose();
    }

    [Fact]
    public async Task An_in_flight_publish_finishes_within_the_grace()
    {
        var gate = Build(TimeSpan.FromSeconds(5));
        await EnqueueGatedAsync();

        await Processor.StartAsync(CancellationToken.None);
        await gate.Entered.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        var stop = Processor.StopAsync(CancellationToken.None);
        gate.Release.SetResult();
        await stop.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Assert.True(gate.Completed.Task.IsCompletedSuccessfully, "the handler ran to completion");
        var message = await SingleMessageAsync();
        Assert.NotNull(message.ProcessedAt);
        // 1, not 0: the claim counts attempts *started*, so a message that publishes first time shows one.
        // The roll-back on the shutdown path only applies to work that did NOT finish.
        Assert.Equal(1, message.Attempts);
    }

    [Fact]
    public async Task A_grace_expiry_does_not_count_a_failed_attempt()
    {
        // MaxAttempts is 10 here: counting a redeploy as an attempt would let ten unlucky deploys abandon
        // a message nobody ever failed to publish.
        //
        // This became load-bearing once the claim started incrementing Attempts up front (so a message
        // that takes the process down still reaches MaxAttempts). The shutdown path has to give that
        // increment back, or MaxAttempts silently becomes a function of how often you deploy.
        var gate = Build(TimeSpan.FromMilliseconds(50));
        await EnqueueGatedAsync();

        await Processor.StartAsync(CancellationToken.None);
        await gate.Entered.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        await Processor.StopAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        var message = await SingleMessageAsync();
        Assert.Null(message.ProcessedAt);
        Assert.Equal(0, message.Attempts);
        Assert.Null(message.Error);
        // And the lease goes back with it: the next boot must see the message immediately, not wait out a
        // LeaseDuration for a claim held by a process that no longer exists.
        Assert.Null(message.ClaimToken);
        Assert.Null(message.ClaimedUntil);
    }

    [Fact]
    public async Task A_processor_that_never_took_a_batch_hands_back_nothing_when_it_stops()
    {
        Build(TimeSpan.FromSeconds(5));
        await EnqueueGatedAsync();
        var elsewhere = Guid.NewGuid();
        var until = TimeProvider.System.GetUtcNow().UtcDateTime.AddHours(1);
        await using (var db = NewContext())
        {
            // Another instance holds the message: nothing is due, so this one claims nothing, however often it polls.
            await db.Set<OutboxMessage>().ExecuteUpdateAsync(
                s => s.SetProperty(m => m.ClaimToken, elsewhere)
                    .SetProperty(m => m.ClaimedUntil, Timestamp.Create(until))
                    .SetProperty(m => m.Attempts, 1),
                TestContext.Current.CancellationToken);
        }

        await Processor.StartAsync(CancellationToken.None);
        await Processor.StopAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        var message = await SingleMessageAsync();
        Assert.Equal(elsewhere, message.ClaimToken);
        Assert.Equal(1, message.Attempts);
        Assert.Null(message.ProcessedAt);
    }

    [Fact]
    public void AddRaskOutbox_now_validates_its_options()
    {
        // Outbox was the only battery whose registration never validated (Jobs, Mail and Cache all did), so
        // PollInterval = Zero used to throw out of `new PeriodicTimer(...)` on the background thread and
        // take the host down at an unrelated moment. Closes #562. Refused when the options are built — at host
        // start, or on the first resolve here — rather than later on a background thread.
        AssertRejected(o => o.PollInterval = TimeSpan.Zero);
    }

    [Fact]
    public void A_negative_grace_is_rejected_when_the_options_are_built() =>
        AssertRejected(o => o.ShutdownGracePeriod = TimeSpan.FromSeconds(-1));

    private static void AssertRejected(Action<OutboxOptions> configure)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddRaskOutbox<OutboxDbContext>(configure);
        using var provider = services.BuildServiceProvider();

        var ex = Assert.Throws<Microsoft.Extensions.Options.OptionsValidationException>(
            () => provider.GetRequiredService<OutboxOptions>());
        Assert.Contains("Rask:Outbox", ex.Message, StringComparison.Ordinal);
    }

    private IHostedService Processor =>
        _provider!.GetServices<IHostedService>().OfType<OutboxProcessor<OutboxDbContext>>().Single();

    private OutboxGate Build(TimeSpan grace)
    {
        var gate = new OutboxGate();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(gate);
        services.AddRaskEvents();
        services.AddRaskData();
        services.AddRaskOutbox<OutboxDbContext>(o =>
        {
            o.PollInterval = TimeSpan.FromMilliseconds(20);
            o.ShutdownGracePeriod = grace;
        });
        services.AddDbContextFactory<OutboxDbContext>((sp, o) => o
            .UseSqlite(_db.ConnectionString)
            .AddInterceptors(sp.GetServices<ISaveChangesInterceptor>()));

        _provider = services.BuildServiceProvider();
        using var db = NewContext();
        db.Database.EnsureCreated();
        return gate;
    }

    private OutboxDbContext NewContext() =>
        _provider!.GetRequiredService<IDbContextFactory<OutboxDbContext>>().CreateDbContext();

    private async Task EnqueueGatedAsync()
    {
        // Raises only the gated event, so the batch holds exactly one message and the assertions below are
        // unambiguous.
        await using var db = NewContext();
        db.Orders.Add(Order.PlaceRaisingGated());
        await db.SaveChangesAsync();
    }

    private async Task<OutboxMessage> SingleMessageAsync()
    {
        await using var db = NewContext();
        return await db.Set<OutboxMessage>().SingleAsync();
    }
}
