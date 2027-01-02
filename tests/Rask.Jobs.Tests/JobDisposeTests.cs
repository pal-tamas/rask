namespace Rask.Jobs.Tests;

/// <summary>
///     A processor whose host is disposed without being stopped — a test's, a host whose stop was cut short — waits for
///     its own loop: nothing of it runs once the dispose has returned.
/// </summary>
public sealed class JobDisposeTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Disposing_an_unstopped_processor_returns_only_once_the_job_it_ran_has_been_recorded()
    {
        var h = new JobsHarness(o => o.ShutdownGracePeriod = TimeSpan.Zero);
        await h.Queue.Enqueue(new ParkJob("a"), Ct);
        await h.Processor.StartAsync(CancellationToken.None);
        await h.Entered("a");
        var processor = h.Jobs;
        var recorder = h.Recorder;

        await h.DisposeAsync();

        Assert.True(processor.ExecuteTask?.IsCompleted);
        Assert.StartsWith("a:", Assert.Single(recorder.Values), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Disposing_a_processor_that_never_started_returns_at_once()
    {
        var h = new JobsHarness();
        var processor = h.Jobs;

        await h.DisposeAsync();

        Assert.Null(processor.ExecuteTask);
    }
}
